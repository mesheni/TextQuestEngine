using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;
using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Model;
namespace TextQuestEngine.Tui;

/// <summary>
/// Полноэкранный TUI-шелл: персистентная раскладка Spectre <see cref="Layout"/>, обновляемая
/// через <see cref="LiveDisplayContext.Refresh()"/>. Регионы: header (название истории),
/// body (панель узла с эффектом печатной машинки), sidebar (инвентарь/переменные),
/// message (журнал сообщений движка), footer (меню/ввод — контент предоставляет TuiInput).
/// Промпты Spectre несовместимы с активным Live-регионом, поэтому ввод реализован
/// собственным циклом клавиш (TuiInput).
/// </summary>
public sealed class TuiShell
{
    private const int MessageLogCapacity = 12;
    private const int SidebarWidth = 28;

    private readonly IAnsiConsole _console;
    private readonly RendererOptions _options;
    private readonly BoxBorder _border;
    private readonly IAssetLocator? _assetLocator;
    private readonly List<string> _messageLog = [];

    private Layout? _root;
    private LiveDisplayContext? _liveContext;
    private string _headerMarkup = string.Empty;
    private string _shownNodeId = string.Empty;
    private string _bodyTitle = string.Empty;
    private IReadOnlyList<SceneBlock> _blocks = Array.Empty<SceneBlock>();
    private int _progress;
    private string _partial = string.Empty;
    private string _accentColor = SceneComposer.DefaultAccent;
    private Style? _accentStyle;
    private GameState? _state;
    private IRenderable _footer = new Markup(string.Empty);

    /// <summary>Создаёт шелл над консолью Spectre.</summary>
    /// <param name="console">Консоль (в тестах — <c>TestConsole</c>).</param>
    /// <param name="options">Настройки рендеринга.</param>
    /// <param name="assetLocator">Локатор ассетов истории; <c>null</c> — арты рендерятся заглушками.</param>
    public TuiShell(IAnsiConsole console, RendererOptions options, IAssetLocator? assetLocator = null)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _assetLocator = assetLocator;
        _border = options.PanelBorderStyle switch
        {
            Core.PanelBorderStyle.Rounded => BoxBorder.Rounded,
            Core.PanelBorderStyle.Double => BoxBorder.Double,
            // BoxBorder.Single не существует в Spectre.Console 0.57.2 — ближайший эквивалент Square.
            Core.PanelBorderStyle.Single => BoxBorder.Square,
            Core.PanelBorderStyle.Heavy => BoxBorder.Heavy,
            Core.PanelBorderStyle.None => BoxBorder.None,
            _ => throw new ArgumentOutOfRangeException(
                nameof(options.PanelBorderStyle),
                options.PanelBorderStyle,
                $"Неизвестный стиль рамки: {options.PanelBorderStyle}."),
        };
    }

    /// <summary><c>true</c>, когда Live-цикл активен (шелл запущен через <see cref="RunAsync"/>).</summary>
    public bool IsRunning => _liveContext is not null;

    /// <summary>Рамка панелей шелла (для футера, который строит TuiInput).</summary>
    public BoxBorder Border => _border;

    /// <summary>Запоминает историю для header-региона (вызывается до <see cref="RunAsync"/>).</summary>
    public void SetStory(StoryDocument story)
    {
        ArgumentNullException.ThrowIfNull(story);

        _headerMarkup = string.IsNullOrWhiteSpace(story.Author)
            ? $"[bold yellow]{MarkupSanitizer.Escape(story.Title)}[/]"
            : $"[bold yellow]{MarkupSanitizer.Escape(story.Title)}[/] [grey]— {MarkupSanitizer.Escape(story.Author)}[/]";
        Refresh();
    }

    /// <summary>
    /// Запускает Live-цикл раскладки и выполняет игровой код внутри него: рендер и ввод
    /// должны происходить в одном Live-контексте, поэтому Engine.RunAsync вызывается из inner.
    /// </summary>
    public async Task RunAsync(Func<Task> inner)
    {
        ArgumentNullException.ThrowIfNull(inner);

        _root = BuildLayout();
        var live = _console.Live(_root).AutoClear(true).Cropping(VerticalOverflowCropping.Bottom);
        await live.StartAsync(async context =>
        {
            _liveContext = context;
            try
            {
                Refresh();
                await inner();
            }
            finally
            {
                _liveContext = null;
            }
        });
    }

    /// <summary>
    /// Показывает узел в body-регионе с эффектом печатной машинки. Повторный показ ТОГО ЖЕ
    /// узла (Look/Save/Help — движок перерисовывает узел после каждой команды) рендерится
    /// мгновенно: печатная машинка включается только при переходе на другой узел.
    /// Журнал сообщений очищается тоже только при смене узла.
    /// Сцена узла: текстовые блоки печатаются посимвольно, арты — появляются целиком;
    /// @theme-директива узла перекрашивает рамку панели (тема держится до следующей).
    /// </summary>
    public async Task ShowNodeAsync(Node node, StoryDocument story, GameState state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(story);

        var scene = SceneComposer.Compose(node, story, _assetLocator, StyleParsing.IsValid);
        if (scene.ThemeName is not null)
        {
            _accentColor = SceneComposer.ResolveAccent(scene.ThemeName);
            _accentStyle = StyleParsing.TryParse(_accentColor);
        }

        // Ранняя синхронная валидация всех текстовых блоков (как в SpectreConsoleRenderer).
        foreach (var block in scene.Blocks)
        {
            if (block is SceneText text)
            {
                _ = new Markup(text.Markup);
            }
        }

        var isNewNode = !string.Equals(_shownNodeId, node.Id, StringComparison.Ordinal);
        if (isNewNode)
        {
            _messageLog.Clear();
            _shownNodeId = node.Id;
        }

        _bodyTitle = node.Title;
        _state = state;
        _blocks = scene.Blocks;

        var msPerChar = _options.TypewriterMsPerChar;
        if (msPerChar == 0 || !isNewNode)
        {
            _progress = _blocks.Count;
            _partial = string.Empty;
            Refresh();
            return;
        }

        _progress = 0;
        _partial = string.Empty;
        var openTags = new List<string>();
        var buffer = new StringBuilder();
        foreach (var block in scene.Blocks)
        {
            if (block is SceneArt)
            {
                // Арт появляется целиком (поблочно, не посимвольно).
                _progress++;
                Refresh();
                continue;
            }

            buffer.Clear();
            openTags.Clear();
            foreach (var segment in MarkupTokenizer.Tokenize(((SceneText)block).Markup))
            {
                if (segment.IsTag)
                {
                    MarkupTokenizer.UpdateTagStack(openTags, segment.Text);
                    continue;
                }

                foreach (var ch in segment.Text)
                {
                    buffer.Append(MarkupTokenizer.Wrap(openTags, ch.ToString()));
                    _partial = buffer.ToString();
                    Refresh();
                    if (msPerChar > 0 && ConsoleInputBuffer.TryReadSkip(_console))
                    {
                        msPerChar = 0;
                    }

                    msPerChar = await TypewriterDelay.DelayAsync(msPerChar, ct);
                }
            }

            _progress++;
            _partial = string.Empty;
        }

        // Нажатия во время анимации не должны «проскакивать» в меню выбора (см. README).
        if (_options.TypewriterMsPerChar > 0)
        {
            ConsoleInputBuffer.Drain(_console);
        }

        // Финальный рендер полного тела (в т.ч. при тихой отмене токена и пропуске).
        _progress = _blocks.Count;
        _partial = string.Empty;
        Refresh();
    }

    /// <summary>
    /// Экран концовки: титры в body-регионе, подсказка в футере, ожидание клавиши
    /// «продолжить» (Enter/Space/Esc). Исчерпание ввода (headless/тесты) — продолжить сразу.
    /// </summary>
    public async Task ShowEndingAsync(StoryDocument story, GameState state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(story);
        ArgumentNullException.ThrowIfNull(state);

        _messageLog.Clear();
        _shownNodeId = string.Empty;
        _bodyTitle = "Конец истории";
        _blocks = [new SceneText(BuildEndingMarkup(story, state))];
        _progress = _blocks.Count;
        _partial = string.Empty;
        SetState(state);
        SetFooter(new Panel(new Markup("[grey]Enter — продолжить[/]"))
        {
            Border = _border,
            Header = new PanelHeader("Титры"),
        });

        await Task.Run(() => ContinueKey.Wait(_console), ct);
    }

    private static string BuildEndingMarkup(StoryDocument story, GameState state)
    {
        var endingTitle = story.Nodes.TryGetValue(state.CurrentNodeId, out var ending)
            ? ending.Title
            : state.CurrentNodeId;
        var lines = new List<string>
        {
            $"[bold yellow]{MarkupSanitizer.Escape(story.Title)}[/]",
        };
        if (!string.IsNullOrWhiteSpace(story.Author))
        {
            lines.Add($"[grey]{MarkupSanitizer.Escape(story.Author)}[/]");
        }

        lines.Add(string.Empty);
        lines.Add($"Концовка: [bold]{MarkupSanitizer.Escape(endingTitle)}[/]");
        lines.Add($"Посещено узлов: {state.Visited.Count} из {story.Nodes.Count}");
        lines.Add(state.Inventory.Count == 0
            ? "[grey]Инвентарь пуст[/]"
            : "Инвентарь: " + MarkupSanitizer.Escape(string.Join(", ", state.Inventory)));
        return string.Join("\n", lines);
    }

    /// <summary>Обновляет состояние для sidebar-региона (инвентарь/переменные).</summary>
    public void SetState(GameState state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        Refresh();
    }

    /// <summary>Добавляет строку в журнал сообщений (емкость ограничена, старые строки вытесняются).</summary>
    public void AddMessage(string markup)
    {
        ArgumentNullException.ThrowIfNull(markup);

        // Ранняя валидация: невалидный markup бросает до изменения состояния журнала.
        _ = new Markup(markup);

        _messageLog.Add(markup);
        if (_messageLog.Count > MessageLogCapacity)
        {
            _messageLog.RemoveRange(0, _messageLog.Count - MessageLogCapacity);
        }

        Refresh();
    }

    /// <summary>Задаёт контент footer-региона (меню, ввод текста, подтверждение).</summary>
    public void SetFooter(IRenderable footer)
    {
        _footer = footer ?? throw new ArgumentNullException(nameof(footer));
        Refresh();
    }

    /// <summary>Перерисовывает все регионы раскладки (no-op вне Live-цикла).</summary>
    public void Refresh()
    {
        if (_liveContext is null || _root is null)
        {
            return;
        }

        _root["Header"].Update(RenderHeader());
        _root["Body"].Update(RenderBody());
        _root["Sidebar"].Update(RenderSidebar());

        var message = _root["Message"];
        if (_messageLog.Count == 0)
        {
            // Layout 0.57.2: Invisible/Visible — fluent-методы, не свойства.
            message.Invisible();
        }
        else
        {
            message.Visible();
            message.Size = _messageLog.Count;
            message.Update(new Markup(string.Join("\n", _messageLog)));
        }

        _root["Footer"].Update(_footer);
        _liveContext.Refresh();
    }

    private Layout BuildLayout()
    {
        var root = new Layout("Root").SplitRows(
            new Layout("Header") { Size = 3 },
            new Layout("Content") { Ratio = 4, MinimumSize = 6 },
            new Layout("Message") { Size = 1 },
            new Layout("Footer") { Ratio = 1, MinimumSize = 3 });

        root["Content"].SplitColumns(
            new Layout("Body"),
            new Layout("Sidebar") { Size = SidebarWidth });

        return root;
    }

    private IRenderable RenderHeader()
        => new Panel(new Markup(_headerMarkup)) { Border = _border, Header = new PanelHeader("История") };

    private IRenderable RenderBody()
    {
        var content = SceneBodyRenderer.Build(_blocks, _progress, _partial, _border, _accentStyle);
        return new Panel(content)
        {
            Border = _border,
            BorderStyle = _accentStyle,
            Header = new PanelHeader(_bodyTitle.Length == 0 ? " " : _bodyTitle),
            Expand = true,
        };
    }

    private IRenderable RenderSidebar()
    {
        if (_state is null)
        {
            return new Markup(string.Empty);
        }

        var grid = new Grid().AddColumn();
        grid.AddRow(new Markup("[bold]Инвентарь[/]"));
        if (_state.Inventory.Count == 0)
        {
            grid.AddRow(new Markup("[grey]пусто[/]"));
        }
        else
        {
            foreach (var item in _state.Inventory)
            {
                grid.AddRow(new Markup("• " + MarkupSanitizer.Escape(item)));
            }
        }

        if (_state.Vars.Count > 0)
        {
            grid.AddRow(new Markup("[bold]Переменные[/]"));
            foreach (var (name, value) in _state.Vars)
            {
                grid.AddRow(new Markup($"{MarkupSanitizer.Escape(name)} = {value}"));
            }
        }

        grid.AddRow(new Markup("[bold]Посещено узлов[/]"));
        grid.AddRow(new Markup(_state.Visited.Count.ToString()));

        return new Panel(grid) { Border = _border, Header = new PanelHeader("Статус") };
    }
}
