using System.Text.Json;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;

namespace TextQuestEngine.Stories.Loading;

/// <summary>Каталожная запись: загруженная история и путь к её файлу сценария.</summary>
/// <param name="Story">Валидная модель истории.</param>
/// <param name="SourcePath">Путь к story.story (или legacy story.json), из которого история загружена.</param>
public sealed record StoryEntry(StoryDocument Story, string SourcePath);

/// <summary>Результат сканирования каталога историй: валидные сценарии + список сбоев.</summary>
/// <param name="Stories">Валидные истории, отсортированные по названию.</param>
/// <param name="Failures">Описания сбоев вида «путь: причина» (битый сценарий, ошибки валидации, конфликт форматов).</param>
public sealed record CatalogResult(IReadOnlyList<StoryEntry> Stories, IReadOnlyList<string> Failures);

/// <summary>
/// Обнаружение сценариев: сканирует подпапки корня на предмет story.story
/// (конвенция stories/&lt;Name&gt;/story.story; story.json — legacy-формат), загружает и валидирует каждую историю.
/// Битые сценарии не рушат каталог — попадают в <see cref="CatalogResult.Failures"/>.
/// </summary>
public sealed class StoryCatalog
{
    /// <summary>Имя файла истории в сценарном формате.</summary>
    public const string StoryFileName = "story.story";

    /// <summary>Legacy-имя файла истории (JSON v1); загружается, если story.story в папке нет.</summary>
    public const string LegacyStoryFileName = "story.json";

    /// <summary>Сканирует корень историй. Несуществующий корень — пустой результат без сбоев
    /// (создание каталогов историй — не ответственность каталога).</summary>
    public CatalogResult Discover(string storiesRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(storiesRoot);

        var entries = new List<StoryEntry>();
        var failures = new List<string>();

        if (!Directory.Exists(storiesRoot))
        {
            return new CatalogResult(entries, failures);
        }

        var loader = new StoryLoader();
        var validator = new StoryValidator();

        foreach (var dir in Directory.EnumerateDirectories(storiesRoot).OrderBy(dir => dir, StringComparer.Ordinal))
        {
            var scriptPath = Path.Combine(dir, StoryFileName);
            var legacyPath = Path.Combine(dir, LegacyStoryFileName);
            if (File.Exists(scriptPath) && File.Exists(legacyPath))
            {
                failures.Add($"{dir}: найдены и {StoryFileName}, и {LegacyStoryFileName} — оставьте один формат истории");
                continue;
            }

            var storyPath = File.Exists(scriptPath) ? scriptPath : legacyPath;
            if (!File.Exists(storyPath))
            {
                continue;
            }

            try
            {
                var story = loader.Load(storyPath);
                var report = validator.Validate(story, dir);
                if (report.HasErrors)
                {
                    var firstError = report.Errors.First(error => error.Level == ValidationErrorLevel.Error);
                    failures.Add($"{storyPath}: {firstError.Message}");
                    continue;
                }

                entries.Add(new StoryEntry(story, storyPath));
            }
            catch (Exception ex) when (
                ex is FileNotFoundException or JsonException or InvalidOperationException
                    or ArgumentException or IOException or UnauthorizedAccessException)
            {
                failures.Add($"{storyPath}: {ex.Message}");
            }
        }

        return new CatalogResult(
            entries.OrderBy(entry => entry.Story.Title, StringComparer.Ordinal).ToList(),
            failures);
    }
}
