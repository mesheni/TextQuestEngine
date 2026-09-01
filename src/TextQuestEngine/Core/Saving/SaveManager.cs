using System.Text.Json;

namespace TextQuestEngine.Core.Saving;

/// <summary>
/// Менеджер сохранений: JSON-снимки GameState (схема v1) в именованных слотах
/// под директорией истории: <c>savesRoot/storyKey/slot.json</c>, где storyKey —
/// санитизированный строковый id истории (читаемое имя каталога). В самих снимках
/// по-прежнему хранится GUID <c>storyId</c> (неизменный контракт схемы v1).
/// </summary>
public sealed class SaveManager : ISaveManager
{
    /// <summary>Текущая версия схемы снимка.</summary>
    public const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    private readonly string _savesRoot;
    private readonly string _storyKey;
    private readonly string _storyId;

    /// <summary>Создаёт менеджер сохранений для одной истории.</summary>
    /// <param name="savesRoot">Корень сохранений. Относительный путь разрешается против
    /// <see cref="AppContext.BaseDirectory"/> (директория build-вывода); на cwd не полагаемся.</param>
    /// <param name="storyKey">Строковый id истории (<see cref="Stories.Model.StoryDocument.StringId"/>) —
    /// источник читаемого имени каталога. Пустая строка допустима: тогда используется
    /// <paramref name="storyId"/> (GUID, как в схеме v1).</param>
    /// <param name="storyId">Id истории для снимков: <c>StoryDocument.Id.ToString()</c>.</param>
    public SaveManager(string savesRoot, string storyKey, string storyId)
    {
        ArgumentException.ThrowIfNullOrEmpty(savesRoot);
        ArgumentException.ThrowIfNullOrEmpty(storyId);

        _savesRoot = Path.IsPathRooted(savesRoot)
            ? Path.GetFullPath(savesRoot)
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, savesRoot));
        _storyId = storyId;
        _storyKey = ResolveStoryKey(storyKey, storyId);

        MigrateLegacyDirectory();
    }

    /// <summary>Директория слотов этой истории.</summary>
    private string StoryDirectory => Path.Combine(_savesRoot, _storyKey);

    /// <inheritdoc/>
    public string Save(GameState state, string slotName)
    {
        ArgumentNullException.ThrowIfNull(state);
        ValidateSlotName(slotName);

        var snapshot = new SaveSnapshotV1(
            SchemaVersion: 1,
            StoryId: _storyId,
            SavedAt: DateTime.UtcNow,
            State: state);

        // Директории создаются при первом сохранении.
        Directory.CreateDirectory(StoryDirectory);

        // Атомарная запись: усечённый после краша файл не должен подменять валидный слот.
        var path = Path.Combine(StoryDirectory, slotName + ".json");
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(snapshot, Options));
        File.Move(tempPath, path, overwrite: true);
        return path;
    }

    /// <inheritdoc/>
    public GameState? Load(string slotName)
    {
        ValidateSlotName(slotName);

        var path = Path.Combine(StoryDirectory, slotName + ".json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Слот '{slotName}' не найден.", path);
        }

        var snapshot = JsonSerializer.Deserialize<SaveSnapshotV1>(File.ReadAllText(path), Options)
            ?? throw new InvalidOperationException($"Файл слота '{slotName}' пуст или повреждён.");

        if (snapshot.SchemaVersion != SchemaVersion)
        {
            throw new InvalidOperationException(
                $"Слот '{slotName}' использует схему v{snapshot.SchemaVersion}, ожидалась v{SchemaVersion}.");
        }

        if (!string.Equals(snapshot.StoryId, _storyId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Слот '{slotName}' принадлежит другой истории (storyId '{snapshot.StoryId}', ожидался '{_storyId}').");
        }

        if (snapshot.State is null)
        {
            throw new InvalidOperationException($"Файл слота '{slotName}' повреждён: отсутствует состояние.");
        }

        return snapshot.State;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ListSlots()
    {
        if (!Directory.Exists(StoryDirectory))
        {
            return [];
        }

        return Directory.EnumerateFiles(StoryDirectory, "*.json")
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(slot => slot, StringComparer.Ordinal)
            .ToList();
    }

    /// <inheritdoc/>
    public void Delete(string slotName)
    {
        ValidateSlotName(slotName);

        var path = Path.Combine(StoryDirectory, slotName + ".json");
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Вычисляет имя каталога истории: недопустимые для имён файлов символы заменяются на «_»,
    /// хвостовые пробелы и точки срезаются (Windows запрещает их в конце имени каталога).
    /// Вырожденный результат («..» и т.п.) откатывается на GUID.
    /// </summary>
    private static string ResolveStoryKey(string storyKey, string storyId)
    {
        var key = string.IsNullOrWhiteSpace(storyKey) ? storyId : storyKey;
        var sanitized = new string(
                key.Select(c => InvalidFileNameChars.Contains(c) ? '_' : c).ToArray())
            .TrimEnd(' ', '.');
        return sanitized.Length == 0 ? storyId : sanitized;
    }

    /// <summary>
    /// Переносит каталог сохранений старого формата (имя = GUID истории) в читаемый каталог
    /// (имя = строковый id). Идемпотентно; сбои ввода-вывода глушатся — миграция не должна
    /// мешать запуску игры (старые файлы в худшем случае остаются на месте).
    /// </summary>
    private void MigrateLegacyDirectory()
    {
        try
        {
            var legacyDir = Path.Combine(_savesRoot, _storyId);
            var targetDir = StoryDirectory;

            if (string.Equals(_storyId, _storyKey, StringComparison.Ordinal) || !Directory.Exists(legacyDir))
            {
                return;
            }

            if (!Directory.Exists(targetDir))
            {
                Directory.Move(legacyDir, targetDir);
                return;
            }

            // Оба каталога существуют: переносим неконфликтующие слоты, конфликтные оставляем в старом.
            foreach (var file in Directory.EnumerateFiles(legacyDir, "*.json"))
            {
                var target = Path.Combine(targetDir, Path.GetFileName(file));
                if (!File.Exists(target))
                {
                    File.Move(file, target);
                }
            }

            if (!Directory.EnumerateFileSystemEntries(legacyDir).Any())
            {
                Directory.Delete(legacyDir);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Миграция некритична: игра продолжает работать с новым каталогом.
        }
    }

    /// <summary>
    /// Имя слота становится именем файла: запрет разделителей путей, «..» и прочих
    /// недопустимых для имен файлов символов — иначе слот мог бы выйти за директорию истории.
    /// </summary>
    private static void ValidateSlotName(string slotName)
    {
        ArgumentException.ThrowIfNullOrEmpty(slotName);

        if (string.IsNullOrWhiteSpace(slotName)
            || slotName.Contains("..", StringComparison.Ordinal)
            || slotName.IndexOfAny(InvalidFileNameChars) >= 0)
        {
            throw new ArgumentException($"Недопустимое имя слота '{slotName}'.");
        }
    }
}
