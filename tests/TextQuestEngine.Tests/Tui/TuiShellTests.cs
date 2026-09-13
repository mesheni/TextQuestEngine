using Spectre.Console;
using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Tui;
using Xunit;

namespace TextQuestEngine.Tests.Tui;

/// <summary>
/// Тесты TuiShell: рендер регионов раскладки внутри Live-цикла над TestConsole
/// (instant-режим, typewriter = 0).
/// </summary>
public class TuiShellTests
{
    private static (TuiShell Shell, TestConsole Console) CreateShell()
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        return (new TuiShell(console, new RendererOptions(TypewriterMsPerChar: 0)), console);
    }

    private static Node SampleNode()
        => new("n1", "Тёмный зал", "Вы нащупываете стену. [bold]Фонарь[/] мерцает.", []);

    private static StoryDocument SampleStory()
        => new(
            Guid.NewGuid(),
            "Демо",
            "",
            "n1",
            new Dictionary<string, Node>(StringComparer.Ordinal) { ["n1"] = SampleNode() });

    private static GameState SampleState()
        => GameState.Initial("n1").MarkVisited("n1").AddItem("фонарь").SetVar("fear", 2);

    /// <summary>
    /// Показ узла рендерит заголовок панели, тело (markup применяется) и сайдбар
    /// (инвентарь + переменные из состояния).
    /// </summary>
    [Fact]
    public async Task RunAsync_ShowNode_RendersBodyTitleAndSidebar()
    {
        var (shell, console) = CreateShell();

        await shell.RunAsync(async () =>
        {
            await shell.ShowNodeAsync(SampleNode(), SampleStory(), SampleState(), default);
        });

        Assert.Contains("Тёмный зал", console.Output, StringComparison.Ordinal);
        Assert.Contains("Фонарь", console.Output, StringComparison.Ordinal);
        Assert.Contains("нащупываете", console.Output, StringComparison.Ordinal);
        Assert.Contains("фонарь", console.Output, StringComparison.Ordinal);
        Assert.Contains("fear = 2", console.Output, StringComparison.Ordinal);
        Assert.Contains("Посещено узлов", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Экран концовки в TUI: титры в body, «продолжить» в футере; исчерпание ввода —
    /// продолжить сразу (headless).
    /// </summary>
    [Fact]
    public async Task RunAsync_ShowEnding_RendersCreditsAndProceedsWhenInputExhausted()
    {
        var (shell, console) = CreateShell();
        var story = new StoryDocument(
            Guid.NewGuid(), "Фонарь", "Демо", "end",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["end"] = new Node("end", "Побег", "Свобода.", []),
            });

        await shell.RunAsync(async () =>
        {
            await shell.ShowEndingAsync(story, GameState.Initial("end").MarkVisited("end"), default);
        });

        Assert.Contains("Конец истории", console.Output, StringComparison.Ordinal);
        Assert.Contains("Побег", console.Output, StringComparison.Ordinal);
        Assert.Contains("Enter — продолжить", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_SetStory_RendersTitleAndAuthorInHeader()
    {
        var (shell, console) = CreateShell();
        var story = new StoryDocument(
            Guid.NewGuid(),
            "Фонарь",
            "TextQuestEngine Demo",
            "n1",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["n1"] = SampleNode(),
            });

        await shell.RunAsync(async () =>
        {
            shell.SetStory(story);
            await shell.ShowNodeAsync(SampleNode(), SampleStory(), SampleState(), default);
        });

        Assert.Contains("Фонарь", console.Output, StringComparison.Ordinal);
        Assert.Contains("TextQuestEngine Demo", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_AddMessage_RendersMessageLine()
    {
        var (shell, console) = CreateShell();

        await shell.RunAsync(async () =>
        {
            await shell.ShowNodeAsync(SampleNode(), SampleStory(), SampleState(), default);
            shell.AddMessage("[green]Сохранено: слот 'autosave'.[/]");
        });

        Assert.Contains("Сохранено: слот 'autosave'.", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Сообщения сохраняются при повторном рендере ТОГО ЖЕ узла (Look/Save) —
    /// но узел не печатается заново посимвольно.
    /// </summary>
    [Fact]
    public async Task RunAsync_SameNodeReRender_KeepsMessages()
    {
        var (shell, console) = CreateShell();

        await shell.RunAsync(async () =>
        {
            await shell.ShowNodeAsync(SampleNode(), SampleStory(), SampleState(), default);
            shell.AddMessage("Сохранено.");
            await shell.ShowNodeAsync(SampleNode(), SampleStory(), SampleState(), default);
        });

        Assert.Contains("Сохранено.", console.Output, StringComparison.Ordinal);
    }

    /// <summary>Переход на ДРУГОЙ узел очищает журнал сообщений.</summary>
    [Fact]
    public async Task RunAsync_NewNode_ClearsMessages()
    {
        var (shell, console) = CreateShell();
        var node2 = new Node("n2", "Погреб", "Холодно.", []);

        await shell.RunAsync(async () =>
        {
            await shell.ShowNodeAsync(SampleNode(), SampleStory(), SampleState(), default);
            shell.AddMessage("Старое сообщение.");
            await shell.ShowNodeAsync(node2, SampleStory(), SampleState().Goto("n2"), default);
        });

        Assert.Contains("Погреб", console.Output, StringComparison.Ordinal);
        // Финальный кадр (после последнего Refresh) не содержит старого сообщения:
        // Live c AutoClear перезаписывает экран, старое затирается.
        var lastRender = console.Output;
        Assert.DoesNotContain("Старое сообщение.", lastRender[lastRender.IndexOf("Погреб", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_SetFooter_RendersFooterContent()
    {
        var (shell, console) = CreateShell();

        await shell.RunAsync(async () =>
        {
            shell.SetFooter(new Markup("[bold]Ваш выбор[/]"));
        });

        Assert.Contains("Ваш выбор", console.Output, StringComparison.Ordinal);
    }

    /// <summary>Refresh вне Live-цикла — no-op без исключений (до запуска RunAsync).</summary>
    [Fact]
    public void Refresh_BeforeRun_IsSafeNoOp()
    {
        var (shell, _) = CreateShell();

        shell.Refresh();
        shell.SetFooter(new Markup("footer"));
        shell.AddMessage("message");
    }

    /// <summary>Невалидный markup в AddMessage бросает до изменения журнала.</summary>
    [Fact]
    public async Task RunAsync_AddMessage_InvalidMarkup_ThrowsInvalidOperationException()
    {
        var (shell, _) = CreateShell();

        await shell.RunAsync(async () =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => Task.Run(() => shell.AddMessage("[bold]незакрытый")));
        });
    }
}
