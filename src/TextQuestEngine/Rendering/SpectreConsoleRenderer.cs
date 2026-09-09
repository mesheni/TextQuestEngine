using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;
using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Rendering;

/// <summary>
/// Рендерер на базе Spectre.Console: реализует async-<see cref="IRenderer"/> (T7).
/// <see cref="RendererOptions.PanelBorderStyle"/> (Spectre-свободный enum из Core) маппится
/// в <see cref="BoxBorder"/>. Эффект печатной машинки: текст дробится на markup-теги
/// и plain-text-раны (<see cref="MarkupTokenizer"/>); видимые символы выводятся посимвольно
/// с задержкой <see cref="RendererOptions.TypewriterMsPerChar"/> (0 — мгновенно).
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
        ArgumentNullException.ThrowIfNull(markup);

        // Ранняя синхронная валидация: плохой markup бросает ДО асинхронного рендеринга (контракт T9).
        _ = new Markup(markup);

        return WriteTypewriterAsync(markup, ct);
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
        ArgumentNullException.ThrowIfNull(node);

        // Ранняя синхронная валидация тела: произвольный валидный Spectre markup проходит насквозь.
        _ = new Markup(node.Body);

        return WriteNodePanelAsync(node, ct);
    }

    /// <inheritdoc/>
    public async Task ShowEndingAsync(StoryDocument story, GameState state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(story);
        ArgumentNullException.ThrowIfNull(state);

        await RuleAsync("- КОНЕЦ -", ct);

        var grid = new Grid().AddColumn();
        grid.AddRow(new Markup($"[bold yellow]{MarkupSanitizer.Escape(story.Title)}[/]"));
        if (!string.IsNullOrWhiteSpace(story.Author))
        {
            grid.AddRow(new Markup($"[grey]{MarkupSanitizer.Escape(story.Author)}[/]"));
        }

        grid.AddRow(new Markup(string.Empty));
        var endingTitle = story.Nodes.TryGetValue(state.CurrentNodeId, out var ending) ? ending.Title : state.CurrentNodeId;
        grid.AddRow(new Markup($"Концовка: [bold]{MarkupSanitizer.Escape(endingTitle)}[/]"));
        grid.AddRow(new Markup($"Посещено узлов: {state.Visited.Count} из {story.Nodes.Count}"));
        grid.AddRow(new Markup(state.Inventory.Count == 0
            ? "[grey]Инвентарь пуст[/]"
            : "Инвентарь: " + MarkupSanitizer.Escape(string.Join(", ", state.Inventory))));

        _console.Write(new Panel(grid) { Border = _border, Header = new PanelHeader("Титры") });
        _console.Write(new Markup("[grey]Enter — продолжить[/]\n"));

        ContinueKey.Wait(_console);
    }

    /// <summary>
    /// Печатная машинка на уровне консоли: markup-теги учитываются (стиль видимых символов
    /// сохраняется обёрткой в активные теги), видимые символы — с задержкой.
    /// Любая клавиша во время анимации пропускает её (остаток печатается мгновенно);
    /// по завершении буфер ввода чистится — нажатия не «проскакивают» в меню выбора.
    /// </summary>
    private async Task WriteTypewriterAsync(string text, CancellationToken ct)
    {
        var msPerChar = _options.TypewriterMsPerChar;
        var openTags = new List<string>();

        foreach (var segment in MarkupTokenizer.Tokenize(text))
        {
            if (segment.IsTag)
            {
                // Голые теги не эмитятся: Markup(tag) в 0.57.2 бросает
                // InvalidOperationException ("malformed markup tag") — только учёт для стиля.
                MarkupTokenizer.UpdateTagStack(openTags, segment.Text);
                continue;
            }

            foreach (var ch in segment.Text)
            {
                _console.Write(new Markup(MarkupTokenizer.Wrap(openTags, ch.ToString())));
                if (msPerChar > 0 && ConsoleInputBuffer.TryReadSkip(_console))
                {
                    msPerChar = 0;
                }

                msPerChar = await DelayAsync(msPerChar, ct);
            }
        }

        DrainAfterTypewriter();
    }

    /// <summary>
    /// Раскладка узла: строка заголовка (Markup), Rule, тело печатной машинки внутри Panel,
    /// затем пустое правило-разделитель.
    /// </summary>
    private async Task WriteNodePanelAsync(Node node, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(node.Title))
        {
            _console.Write(new Markup(node.Title));
        }

        _console.Write(new Rule(string.Empty));

        var msPerChar = _options.TypewriterMsPerChar;
        if (msPerChar == 0)
        {
            // Мгновенный режим (в тестах): панель пишется целиком без LiveDisplay-перерисовок.
            _console.Write(CreateBodyPanel(new Markup(node.Body)));
        }
        else
        {
            await WritePanelTypewriterAsync(node.Body, ct);
        }

        // Пустое правило-разделитель после панели.
        _console.Write(new Rule(string.Empty));
    }

    private async Task WritePanelTypewriterAsync(string body, CancellationToken ct)
    {
        var msPerChar = _options.TypewriterMsPerChar;
        var openTags = new List<string>();
        var styledBuffer = new StringBuilder();

        var live = _console.Live(CreateBodyPanel(new Markup(string.Empty)));
        await live.StartAsync(async context =>
        {
            foreach (var segment in MarkupTokenizer.Tokenize(body))
            {
                if (segment.IsTag)
                {
                    MarkupTokenizer.UpdateTagStack(openTags, segment.Text);
                    continue;
                }

                foreach (var ch in segment.Text)
                {
                    // Буфер хранит УЖЕ обёрнутые символы, чтобы ранее набранный
                    // стилизованный текст не терял стиль при перерисовке панели.
                    styledBuffer.Append(MarkupTokenizer.Wrap(openTags, ch.ToString()));
                    context.UpdateTarget(CreateBodyPanel(new Markup(styledBuffer.ToString())));
                    if (msPerChar > 0 && ConsoleInputBuffer.TryReadSkip(_console))
                    {
                        msPerChar = 0;
                    }

                    msPerChar = await DelayAsync(msPerChar, ct);
                }
            }
        });

        DrainAfterTypewriter();
    }

    /// <summary>
    /// Чистит буфер после анимации — но только если анимация вообще работала с задержкой
    /// (мгновенный режим — это тесты: их пушнутые клавиши не должны вычитываться).
    /// </summary>
    private void DrainAfterTypewriter()
    {
        if (_options.TypewriterMsPerChar > 0)
        {
            ConsoleInputBuffer.Drain(_console);
        }
    }

    private Panel CreateBodyPanel(IRenderable content) => new(content) { Border = _border };

    /// <summary>
    /// Задержка печатной машинки. Отмена токена тихая: при отмене возвращается 0
    /// (задержки отключаются, остаток текста рендерится мгновенно),
    /// <see cref="OperationCanceledException"/> наружу не выходит.
    /// </summary>
    private static async Task<int> DelayAsync(int msPerChar, CancellationToken ct)
    {
        if (msPerChar <= 0)
        {
            return 0;
        }

        try
        {
            await Task.Delay(msPerChar, ct);
            return msPerChar;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
    }
}
