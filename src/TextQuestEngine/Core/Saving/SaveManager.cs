using System.Text.Json;

namespace TextQuestEngine.Core.Saving;

/// <summary>
/// Менеджер сохранений: JSON-снимки GameState (схема v1) в именованных слотах
/// под директорией истории: <c>savesRoot/storyId/slot.json</c>.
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

    private readonly string _savesRoot;
    private readonly string _storyId;

    /// <summary>Создаёт менеджер сохранений для одной истории.</summary>
    /// <param name="savesRoot">Корень сохранений. Относительный путь разрешается против
    /// <see cref="AppContext.BaseDirectory"/> (директория build-вывода); на cwd не полагаемся.</param>
    /// <param name="storyId">Id истории = <c>StoryDocument.Id.ToString()</c>.</param>
    public SaveManager(string savesRoot, string storyId)
    {
        ArgumentException.ThrowIfNullOrEmpty(savesRoot);
        ArgumentException.ThrowIfNullOrEmpty(storyId);

        _savesRoot = Path.IsPathRooted(savesRoot)
            ? Path.GetFullPath(savesRoot)
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, savesRoot));
        _storyId = storyId;
    }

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
        var directory = Path.Combine(_savesRoot, _storyId);
        Directory.CreateDirectory(directory);

        // Атомарная запись: усечённый после краша файл не должен подменять валидный слот.
        var path = Path.Combine(directory, slotName + ".json");
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(snapshot, Options));
        File.Move(tempPath, path, overwrite: true);
        return path;
    }

    /// <inheritdoc/>
    public GameState? Load(string slotName)
    {
        ValidateSlotName(slotName);

        var path = Path.Combine(_savesRoot, _storyId, slotName + ".json");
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
        var directory = Path.Combine(_savesRoot, _storyId);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory.EnumerateFiles(directory, "*.json")
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(slot => slot, StringComparer.Ordinal)
            .ToList();
    }

    /// <inheritdoc/>
    public void Delete(string slotName)
    {
        ValidateSlotName(slotName);

        var path = Path.Combine(_savesRoot, _storyId, slotName + ".json");
        if (File.Exists(path))
        {
            File.Delete(path);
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
            || slotName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"Недопустимое имя слота '{slotName}'.");
        }
    }
}
