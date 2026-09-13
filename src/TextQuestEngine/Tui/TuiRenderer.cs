using Spectre.Console;
using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Tui;

/// <summary>
/// Реализация <see cref="IRenderer"/> для полноэкранного TUI: вместо потокового вывода
/// обновляет регионы <see cref="TuiShell"/>. <see cref="IRenderer.WriteMarkupAsync"/> попадает
/// в журнал сообщений шелла; сплэш (figlet) выводится потоком ДО запуска Live-цикла,
/// поэтому внутри Live-цикла <see cref="IRenderer.FigletTitleAsync"/> — no-op.
/// </summary>
public sealed class TuiRenderer : IRenderer
{
    private readonly TuiShell _shell;
    private readonly IAnsiConsole _console;

    /// <summary>Создаёт TUI-рендерер над шеллом.</summary>
    /// <param name="shell">TUI-шелл, владеющий раскладкой.</param>
    /// <param name="console">Консоль для внеэкранного вывода (сплэш до Live-цикла).</param>
    public TuiRenderer(TuiShell shell, IAnsiConsole console)
    {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _console = console ?? throw new ArgumentNullException(nameof(console));
    }

    /// <inheritdoc/>
    public Task WriteMarkupAsync(string markup, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(markup);

        // Валидация внутри AddMessage (ранний синхронный throw на плохом markup).
        _shell.AddMessage(markup);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RuleAsync(string? title = null, CancellationToken ct = default)
    {
        _shell.AddMessage(string.IsNullOrWhiteSpace(title)
            ? "[grey]────────[/]"
            : $"[grey]── {title} ──[/]");
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task FigletTitleAsync(string text, CancellationToken ct = default)
    {
        // Сплэш выводится до запуска Live-цикла (TuiShell.RunAsync); внутри цикла
        // figlet несовместим с Live-перерисовкой — игнорируем.
        if (!_shell.IsRunning)
        {
            _console.Write(new FigletText(text));
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task AsciiArtBlockAsync(string ascii, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ascii);

        // Как текст в журнал сообщений (экранированно), без пиксельного рендера.
        _shell.AddMessage(MarkupSanitizer.Escape(ascii).ReplaceLineEndings("\n"));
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
    public async Task NodePanelAsync(Node node, StoryDocument story, GameState state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(story);

        await _shell.ShowNodeAsync(node, story, state, ct);
    }

    /// <inheritdoc/>
    public async Task ShowEndingAsync(StoryDocument story, GameState state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(story);
        ArgumentNullException.ThrowIfNull(state);

        await _shell.ShowEndingAsync(story, state, ct);
    }
}
