using Spectre.Console;
using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Rendering;

/// <summary>
/// Рендерер на базе Spectre.Console: реализует async-<see cref="IRenderer"/> (T7).
/// <see cref="RendererOptions.PanelBorderStyle"/> (Spectre-свободный enum из Core) маппится
/// в <see cref="BoxBorder"/>. Эффект печатной машинки и полная раскладка NodePanelAsync — T10.
/// </summary>
public sealed class SpectreConsoleRenderer : IRenderer
{
    private readonly IAnsiConsole _console;
    private readonly RendererOptions _options;
    private readonly BoxBorder _border;

    /// <summary>Создаёт рендерер над консолью Spectre.</summary>
    /// <param name="console">Консоль (в тестах — <c>Spectre.Console.Testing.TestConsole</c>).</param>
    /// <param name="options">Настройки рендеринга.</param>
    public SpectreConsoleRenderer(IAnsiConsole console, RendererOptions options)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _border = options.PanelBorderStyle switch
        {
            Core.PanelBorderStyle.Rounded => BoxBorder.Rounded,
            Core.PanelBorderStyle.Double => BoxBorder.Double,
            // BoxBorder.Single не существует в Spectre.Console 0.57.2 —
            // ближайший эквивалент одинарной линии — BoxBorder.Square.
            Core.PanelBorderStyle.Single => BoxBorder.Square,
            Core.PanelBorderStyle.Heavy => BoxBorder.Heavy,
            Core.PanelBorderStyle.None => BoxBorder.None,
            _ => throw new ArgumentOutOfRangeException(
                nameof(options.PanelBorderStyle),
                options.PanelBorderStyle,
                $"Неизвестный стиль рамки: {options.PanelBorderStyle}."),
        };
    }

    /// <inheritdoc/>
    public Task WriteMarkupAsync(string markup, CancellationToken ct)
    {
        _console.Write(new Markup(markup));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RuleAsync(string? title = null, CancellationToken ct = default)
    {
        _console.Write(new Rule(title ?? string.Empty));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task FigletTitleAsync(string text, CancellationToken ct)
    {
        // Дефолтный шрифт: new FigletText(text) — свойство FigletText.DefaultFont отсутствует.
        _console.Write(new FigletText(text));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task AsciiArtBlockAsync(string ascii, CancellationToken ct)
    {
        // Без CanvasImage: пиксельная отрисовка запрещена ограждениями плана.
        _console.Write(new Panel(new Text(ascii)) { Border = _border });
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task LayoutAsync(Func<Task> header, Func<Task> body, Func<Task> footer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(footer);

        await header();
        await body();
        await footer();
    }

    /// <inheritdoc/>
    public Task NodePanelAsync(Node node, GameState state, CancellationToken ct)
    {
        // Базовый вариант (T9): панель со стилизованным Body узла (markup-проход) и заголовком.
        // Печатная машинка и список выборов добавляются в T10.
        var panel = new Panel(new Markup(node.Body))
        {
            Border = _border,
            Header = string.IsNullOrWhiteSpace(node.Title)
                ? null
                : new PanelHeader(node.Title),
        };

        _console.Write(panel);
        return Task.CompletedTask;
    }
}
