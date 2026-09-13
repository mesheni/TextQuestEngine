using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Core;

/// <summary>
/// Абстракция рендеринга движка. Async-aware: эффект печатной машинки (T10) может
/// <c>await Task.Delay</c> без ретрофита поверхности. Реализация — SpectreConsoleRenderer (T9).
/// Никакой зависимости от Spectre.Console на уровне абстракции.
/// </summary>
public interface IRenderer
{
    /// <summary>Выводит текст с markup-разметкой (эффект печатной машинки применяется здесь).</summary>
    Task WriteMarkupAsync(string markup, CancellationToken ct);

    /// <summary>Выводит разделитель-правило с необязательным заголовком.</summary>
    Task RuleAsync(string? title = null, CancellationToken ct = default);

    /// <summary>Выводит крупный Figlet-заголовок.</summary>
    Task FigletTitleAsync(string text, CancellationToken ct);

    /// <summary>Выводит блок ASCII-арта.</summary>
    Task AsciiArtBlockAsync(string ascii, CancellationToken ct);

    /// <summary>Выводит регион-раскладку: header/body/footer как независимые секции.</summary>
    Task LayoutAsync(Func<Task> header, Func<Task> body, Func<Task> footer, CancellationToken ct);

    /// <summary>Выводит панель узла: заголовок, текст повествования, реплики персонажей и доступные выборы.</summary>
    Task NodePanelAsync(Node node, StoryDocument story, GameState state, CancellationToken ct);

    /// <summary>
    /// Показывает экран концовки (титры: название, автор, финальная сцена, статистика) и ждёт
    /// клавишу «продолжить» (Enter/Space/Esc); реализация сама обрабатывает ввод.
    /// </summary>
    Task ShowEndingAsync(StoryDocument story, GameState state, CancellationToken ct);
}
