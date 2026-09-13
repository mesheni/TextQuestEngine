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
    private readonly IAssetLocator? _assetLocator;
    private string _accentColor = SceneComposer.DefaultAccent;

    /// <summary>Создаёт рендерер над консолью Spectre.</summary>
    /// <param name="console">Консоль (в тестах — <c>Spectre.Console.Testing.TestConsole</c>).</param>
    /// <param name="options">Настройки рендеринга.</param>
    /// <param name="assetLocator">Локатор ассетов истории; <c>null</c> — арты рендерятся заглушками.</param>
    public SpectreConsoleRenderer(IAnsiConsole console, RendererOptions options, IAssetLocator? assetLocator = null)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _assetLocator = assetLocator;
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
    public Task NodePanelAsync(Node node, StoryDocument story, GameState state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(story);

        var scene = ComposeScene(node, story);

        // Ранняя синхронная валидация: произвольный валидный Spectre markup проходит насквозь.
        foreach (var block in scene.Blocks)
        {
            if (block is SceneText text)
            {
                _ = new Markup(text.Markup);
            }
        }

        return WriteNodePanelAsync(node, scene, ct);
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
    /// Раскладка узла: строка заголовка (в цвете темы), Rule, тело сцены печатной машинки внутри
    /// панели (рамка в цвете темы), затем пустое правило-разделитель.
    /// </summary>
    private async Task WriteNodePanelAsync(Node node, ComposedScene scene, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(node.Title))
        {
            _console.Write(new Markup($"[bold {_accentColor}]{node.Title}[/]"));
        }

        _console.Write(new Rule(string.Empty));

        var msPerChar = _options.TypewriterMsPerChar;
        if (msPerChar == 0)
        {
            // Мгновенный режим (в тестах): панель пишется целиком без LiveDisplay-перерисовок.
            _console.Write(CreateBodyPanel(
                SceneBodyRenderer.Build(scene.Blocks, scene.Blocks.Count, string.Empty, _border, AccentStyle()),
                _border,
                AccentStyle()));
        }
        else
        {
            await WritePanelTypewriterAsync(scene, ct);
        }

        // Пустое правило-разделитель после панели.
        _console.Write(new Rule(string.Empty));
    }

    private async Task WritePanelTypewriterAsync(ComposedScene scene, CancellationToken ct)
    {
        var msPerChar = _options.TypewriterMsPerChar;
        var accent = AccentStyle();
        var live = _console.Live(CreateBodyPanel(
            SceneBodyRenderer.Build(scene.Blocks, 0, string.Empty, _border, accent), _border, accent));

        await live.StartAsync(async context =>
        {
            var progress = 0;
            foreach (var block in scene.Blocks)
            {
                if (block is SceneArt)
                {
                    // Арт появляется целиком (поблочно, не посимвольно).
                    progress++;
                    context.UpdateTarget(CreateBodyPanel(
                        SceneBodyRenderer.Build(scene.Blocks, progress, string.Empty, _border, accent),
                        _border,
                        accent));
                    continue;
                }

                var styledBuffer = new StringBuilder();
                var openTags = new List<string>();
                foreach (var segment in MarkupTokenizer.Tokenize(((SceneText)block).Markup))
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
                        // Буфер хранит УЖЕ обёрнутые символы, чтобы ранее набранный
                        // стилизованный текст не терял стиль при перерисовке панели.
                        styledBuffer.Append(MarkupTokenizer.Wrap(openTags, ch.ToString()));
                        context.UpdateTarget(CreateBodyPanel(
                            SceneBodyRenderer.Build(scene.Blocks, progress, styledBuffer.ToString(), _border, accent),
                            _border,
                            accent));
                        if (msPerChar > 0 && ConsoleInputBuffer.TryReadSkip(_console))
                        {
                            msPerChar = 0;
                        }

                        msPerChar = await DelayAsync(msPerChar, ct);
                    }
                }

                progress++;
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

    private Panel CreateBodyPanel(IRenderable content, BoxBorder border, Style? accent)
        => SceneBodyRenderer.CreateBodyPanel(content, border, accent);

    /// <summary>Компоновка сцены + применение темы узла (тема сохраняется до следующей @theme).</summary>
    private ComposedScene ComposeScene(Node node, StoryDocument story)
    {
        var scene = SceneComposer.Compose(node, story, _assetLocator, StyleParsing.IsValid);
        if (scene.ThemeName is not null)
        {
            _accentColor = SceneComposer.ResolveAccent(scene.ThemeName);
        }

        return scene;
    }

    private Style? AccentStyle() => StyleParsing.TryParse(_accentColor);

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
