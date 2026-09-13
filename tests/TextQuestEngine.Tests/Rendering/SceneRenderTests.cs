using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Tui;
using Xunit;

namespace TextQuestEngine.Tests.Rendering;

/// <summary>
/// Рендеринг сцены в потоковом рендерере и TUI-шелле: реплики «Имя: текст»,
/// ASCII-арт панелью, заглушка отсутствующего арта, применимость темы (акцент не роняет вывод).
/// </summary>
public class SceneRenderTests
{
    private sealed class StubLocator(string? art) : IAssetLocator
    {
        public string? ResolveAudio(string name) => null;

        public string? ReadArt(string name) => art;
    }

    private static StoryDocument Story(Node node, params Character[] characters)
        => new(
            Guid.NewGuid(),
            "Демо",
            "",
            node.Id,
            new Dictionary<string, Node>(StringComparer.Ordinal) { [node.Id] = node },
            StringId: "",
            characters.Length > 0 ? characters : null);

    [Fact]
    public async Task NodePanelAsync_SceneWithSay_RendersSpeakerNameAndText()
    {
        var console = new TestConsole();
        var renderer = new SpectreConsoleRenderer(console, new RendererOptions(TypewriterMsPerChar: 0));
        var node = new Node("s", "Шёпоты", "", [], [new Say("w", "Ты слышишь меня?")]);
        var story = Story(node, new Character("w", "Шёпот", "purple"));

        await renderer.NodePanelAsync(node, story, GameState.Initial("s"), default);

        Assert.Contains("Шёпот:", console.Output, StringComparison.Ordinal);
        Assert.Contains("Ты слышишь меня?", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NodePanelAsync_SceneWithArt_RendersArtContent()
    {
        var console = new TestConsole();
        var renderer = new SpectreConsoleRenderer(console, new RendererOptions(TypewriterMsPerChar: 0), new StubLocator("|| || ||"));
        var node = new Node("s", "Зал", "", [], [
            new Paragraph("Текст."),
            new SceneDirective(SceneDirectiveKind.Art, "hall"),
        ]);
        var story = Story(node);

        await renderer.NodePanelAsync(node, story, GameState.Initial("s"), default);

        Assert.Contains("|| || ||", console.Output, StringComparison.Ordinal);
        Assert.Contains("Текст.", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NodePanelAsync_MissingArt_RendersPlaceholderNotCrash()
    {
        var console = new TestConsole();
        var renderer = new SpectreConsoleRenderer(console, new RendererOptions(TypewriterMsPerChar: 0), new StubLocator(null));
        var node = new Node("s", "Зал", "", [], [new SceneDirective(SceneDirectiveKind.Art, "ghost_art")]);
        var story = Story(node);

        await renderer.NodePanelAsync(node, story, GameState.Initial("s"), default);

        Assert.Contains("ghost_art", console.Output, StringComparison.Ordinal);
        Assert.Contains("недоступен", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NodePanelAsync_ThemeDanger_StillRendersAllContent()
    {
        // TestConsole без цветового профиля: акцент не виден в выводе — важно, что тема не роняет рендер.
        var console = new TestConsole();
        var renderer = new SpectreConsoleRenderer(console, new RendererOptions(TypewriterMsPerChar: 0));
        var node = new Node("s", "Коридор", "Мрак.", [], [
            new SceneDirective(SceneDirectiveKind.Theme, "danger"),
            new Paragraph("Мрак."),
        ]);
        var story = Story(node);

        await renderer.NodePanelAsync(node, story, GameState.Initial("s"), default);

        Assert.Contains("Коридор", console.Output, StringComparison.Ordinal);
        Assert.Contains("Мрак.", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TuiShell_SceneWithSayAndArt_RendersBoth()
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        var shell = new TuiShell(console, new RendererOptions(TypewriterMsPerChar: 0), new StubLocator("~~~~"));
        var node = new Node("s", "Зал", "", [], [
            new Paragraph("Тело."),
            new SceneDirective(SceneDirectiveKind.Art, "hall"),
            new Say("w", "Рядом."),
        ]);
        var story = Story(node, new Character("w", "Шёпот"));

        await shell.RunAsync(async () =>
        {
            await shell.ShowNodeAsync(node, story, GameState.Initial("s").MarkVisited("s"), default);
        });

        Assert.Contains("Тело.", console.Output, StringComparison.Ordinal);
        Assert.Contains("~~~~", console.Output, StringComparison.Ordinal);
        Assert.Contains("Шёпот:", console.Output, StringComparison.Ordinal);
        Assert.Contains("Рядом.", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TuiShell_TypewriterAnimation_TextBlocksTypedArtAppears()
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        var shell = new TuiShell(console, new RendererOptions(TypewriterMsPerChar: 1), new StubLocator("####"));
        var node = new Node("s", "Зал", "", [], [
            new Paragraph("Длинный текст сцены для анимации."),
            new SceneDirective(SceneDirectiveKind.Art, "hall"),
        ]);
        var story = Story(node);

        // Клавиша-пропуск + хвост: анимация завершается, арт и текст — в выводе.
        console.Input.PushKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));

        await shell.RunAsync(async () =>
        {
            await shell.ShowNodeAsync(node, story, GameState.Initial("s").MarkVisited("s"), default);
        });

        Assert.Contains("Длинный текст", console.Output, StringComparison.Ordinal);
        Assert.Contains("####", console.Output, StringComparison.Ordinal);
    }
}
