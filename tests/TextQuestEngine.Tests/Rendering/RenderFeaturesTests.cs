using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Rendering;

/// <summary>
/// Тесты функций рендеринга (T10): печатная машинка, NodePanel, markup-проход, region-layout.
/// </summary>
public class RenderFeaturesTests
{
    private static SpectreConsoleRenderer CreateRenderer(TestConsole console, RendererOptions? options = null)
        => new(console, options ?? new RendererOptions(TypewriterMsPerChar: 0));

    private static Node Node(string body) => new("n1", "Локация", body, []);

    /// <summary>Узел + история-обёртка для нового контракта NodePanelAsync.</summary>
    private static (Node Node, StoryDocument Story) Scene(string body)
    {
        var node = Node(body);
        var story = new StoryDocument(
            Guid.NewGuid(),
            "Т",
            "",
            "n1",
            new Dictionary<string, Node>(StringComparer.Ordinal) { ["n1"] = node });
        return (node, story);
    }

    /// <summary>
    /// NodePanelAsync с TypewriterMsPerChar=0 пишет полное тело немедленно.
    /// </summary>
    [Fact]
    public async Task NodePanelAsync_TypewriterMsPerCharZero_WritesFullBodyImmediately()
    {
        var console = new TestConsole();
        var renderer = CreateRenderer(console);
        var body = "Ты стоишь на перекрёстке. Воет ветер.";
        var (node, story) = Scene(body);

        await renderer.NodePanelAsync(node, story, GameState.Initial("n1"), default);

        Assert.Contains(body, console.Output, StringComparison.Ordinal);
        Assert.Contains("Локация", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Тело с [bold]boss[/] рендерит стилизованный текст: markup проходит насквозь,
    /// видимый текст присутствует в выводе.
    /// </summary>
    [Fact]
    public async Task NodePanelAsync_BodyWithBoldMarkup_RendersStyledTextContainingBoss()
    {
        var console = new TestConsole();
        var renderer = CreateRenderer(console);
        var (node, story) = Scene("Стражник: [bold]boss[/] рядом.");

        await renderer.NodePanelAsync(node, story, GameState.Initial("n1"), default);

        Assert.Contains("boss", console.Output, StringComparison.Ordinal);
        Assert.Contains("Стражник:", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// LayoutAsync вызывает header/body/footer по порядку.
    /// </summary>
    [Fact]
    public async Task LayoutAsync_InvokesSectionsInOrder()
    {
        var console = new TestConsole();
        var renderer = CreateRenderer(console);
        var order = new List<string>();

        await renderer.LayoutAsync(
            () =>
            {
                order.Add("header");
                return Task.CompletedTask;
            },
            () =>
            {
                order.Add("body");
                return Task.CompletedTask;
            },
            () =>
            {
                order.Add("footer");
                return Task.CompletedTask;
            },
            default);

        Assert.Equal(new[] { "header", "body", "footer" }, order);
    }

    /// <summary>
    /// QA failure: TypewriterMsPerChar=0 с отменённым токеном завершается немедленно,
    /// без await'а Task.Delay; OperationCanceledException наружу не выходит.
    /// </summary>
    [Fact]
    public async Task NodePanelAsync_TypewriterMsPerCharZero_WithCancelledToken_CompletesImmediately()
    {
        var console = new TestConsole();
        var renderer = CreateRenderer(console);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var (node, story) = Scene("Полный текст узла.");

        // Не должно бросать OperationCanceledException.
        await renderer.NodePanelAsync(node, story, GameState.Initial("n1"), cts.Token);

        Assert.Contains("Полный текст узла.", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Отменённый токен при TypewriterMsPerChar>0: задержки отключаются после отмены,
    /// остаток рендерится мгновенно, OCE глотается внутри эффекта.
    /// </summary>
    [Fact]
    public async Task WriteMarkupAsync_TypewriterActive_WithCancelledToken_RendersRestInstantlyWithoutOce()
    {
        var console = new TestConsole();
        var renderer = CreateRenderer(console, new RendererOptions(TypewriterMsPerChar: 100));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await renderer.WriteMarkupAsync("abcdef", cts.Token);

        // Первый символ записан до отмены; остаток — мгновенно после отмены; OCE наружу не вышел.
        Assert.Contains("abcdef", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Нажатия во время анимации: любая клавиша пропускает печатную машинку (полное тело
    /// выведено), буфер после анимации чист — клавиши не «проскакивают» в меню выбора.
    /// </summary>
    [Fact]
    public async Task NodePanelAsync_KeysPressedDuringTypewriter_SkipAnimationAndDrainBuffer()
    {
        var console = new TestConsole();
        const string body = "Длинный текст сцены для эффекта печатной машинки.";
        var renderer = CreateRenderer(console, new RendererOptions(TypewriterMsPerChar: 5));
        var (node, story) = Scene(body);

        console.Input.PushKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
        console.Input.PushKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
        console.Input.PushKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));

        await renderer.NodePanelAsync(node, story, GameState.Initial("n1"), default);

        Assert.Contains(body, console.Output, StringComparison.Ordinal);
        Assert.False(console.Input.IsKeyAvailable(), "буфер должен быть чист после анимации");
    }

    /// <summary>
    /// Экран концовки: титры (название, концовка, статистика) в выводе; без нажатий —
    /// не блокируется (headless), с нажатой не-клавишей продолжения — ждёт Enter.
    /// </summary>
    [Fact]
    public async Task ShowEndingAsync_RendersCredits_WaitsForContinueKey()
    {
        var console = new TestConsole();
        var renderer = CreateRenderer(console);
        var story = new StoryDocument(
            Guid.NewGuid(), "Фонарь", "Демо", "end",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["end"] = new Node("end", "Побег", "Свобода.", []),
            });
        var state = GameState.Initial("end").MarkVisited("end").AddItem("lantern");

        // Не-клавиша продолжения: Q игнорируется, Enter — «продолжить».
        console.Input.PushKey(new ConsoleKeyInfo('q', ConsoleKey.Q, false, false, false));
        console.Input.PushKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));

        await renderer.ShowEndingAsync(story, state, default);

        Assert.Contains("Фонарь", console.Output, StringComparison.Ordinal);
        Assert.Contains("Побег", console.Output, StringComparison.Ordinal);
        Assert.Contains("Концовка", console.Output, StringComparison.Ordinal);
        Assert.Contains("Посещено узлов: 1 из 1", console.Output, StringComparison.Ordinal);
        Assert.Contains("lantern", console.Output, StringComparison.Ordinal);
        Assert.False(console.Input.IsKeyAvailable(), "обе клавиши должны быть вычитаны");
    }

    /// <summary>
    /// Экран концовки с исчерпанным вводом (headless): сразу продолжить, без зависания.
    /// </summary>
    [Fact]
    public async Task ShowEndingAsync_NoInputAvailable_ProceedsImmediately()
    {
        var console = new TestConsole();
        var renderer = CreateRenderer(console);
        var story = new StoryDocument(
            Guid.NewGuid(), "T", "", "end",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["end"] = new Node("end", "Финал", "Тело.", []),
            });

        await renderer.ShowEndingAsync(story, GameState.Initial("end"), default);

        Assert.Contains("Финал", console.Output, StringComparison.Ordinal);
    }
}
