using System.Text.Json;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;

namespace TextQuestEngine.Stories.Loading;

/// <summary>Каталожная запись: загруженная история и путь к её story.json.</summary>
/// <param name="Story">Валидная модель истории.</param>
/// <param name="SourcePath">Путь к story.json, из которого история загружена.</param>
public sealed record StoryEntry(StoryDocument Story, string SourcePath);

/// <summary>Результат сканирования каталога историй: валидные сценарии + список сбоев.</summary>
/// <param name="Stories">Валидные истории, отсортированные по названию.</param>
/// <param name="Failures">Описания сбоев вида «путь: причина» (битый JSON, ошибки валидации).</param>
public sealed record CatalogResult(IReadOnlyList<StoryEntry> Stories, IReadOnlyList<string> Failures);

/// <summary>
/// Обнаружение сценариев: сканирует подпапки корня на предмет story.json
/// (конвенция stories/&lt;Name&gt;/story.json), загружает и валидирует каждую историю.
/// Битые сценарии не рушат каталог — попадают в <see cref="CatalogResult.Failures"/>.
/// </summary>
public sealed class StoryCatalog
{
    /// <summary>Имя файла истории внутри папки сценария.</summary>
    public const string StoryFileName = "story.json";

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
            var storyPath = Path.Combine(dir, StoryFileName);
            if (!File.Exists(storyPath))
            {
                continue;
            }

            try
            {
                var story = loader.Load(storyPath);
                var report = validator.Validate(story);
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
