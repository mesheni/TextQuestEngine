using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Core;

/// <summary>
/// Компоновка сцены узла: абзацы/реплики/арты по порядку, разрешение темы в акцент,
/// fallback-цвета персонажей, заглушки для отсутствующих артов.
/// </summary>
public class SceneComposerTests
{
    private static StoryDocument Story(params Character[] characters)
        => new(
            Guid.NewGuid(),
            "Демо",
            "",
            "s",
            new Dictionary<string, Node>(StringComparer.Ordinal),
            StringId: "",
            characters.Length > 0 ? characters : null);

    private sealed class StubLocator(Dictionary<string, string> arts) : IAssetLocator
    {
        public string? ResolveAudio(string name) => null;

        public string? ReadArt(string name)
            => arts.TryGetValue(name, out var art) ? art : null;
    }

    [Fact]
    public void Compose_NodeWithoutScene_SingleBodyBlock()
    {
        var story = Story();
        var node = new Node("s", "Локация", "Тело целиком.", []);

        var scene = SceneComposer.Compose(node, story, null);

        Assert.Null(scene.ThemeName);
        var block = Assert.Single(scene.Blocks);
        var text = Assert.IsType<SceneText>(block);
        Assert.Equal("Тело целиком.", text.Markup);
    }

    [Fact]
    public void Compose_SayLine_UsesCharacterNameAndColor()
    {
        var story = Story(new Character("w", "Шёпот", "purple"));
        var node = new Node("s", "Локация", "", [], [new Say("w", "Я здесь.")]);

        var scene = SceneComposer.Compose(node, story, null);

        var text = Assert.IsType<SceneText>(Assert.Single(scene.Blocks));
        Assert.Equal("[purple bold]Шёпот:[/] Я здесь.", text.Markup);
    }

    [Fact]
    public void Compose_SayUnknownSpeaker_FallsBackToIdAndDefaultAccent()
    {
        var story = Story();
        var node = new Node("s", "Локация", "", [], [new Say("nobody", "Привет.")]);

        var scene = SceneComposer.Compose(node, story, null);

        var text = Assert.IsType<SceneText>(Assert.Single(scene.Blocks));
        Assert.Equal($"[{SceneComposer.DefaultAccent} bold]nobody:[/] Привет.", text.Markup);
    }

    [Fact]
    public void Compose_InvalidCharacterColor_FallsBackToDefault()
    {
        var story = Story(new Character("w", "Шёпот", "not-a-color!"));
        var node = new Node("s", "Локация", "", [], [new Say("w", "Привет.")]);

        var scene = SceneComposer.Compose(node, story, null, TextQuestEngine.Rendering.StyleParsing.IsValid);

        var text = Assert.IsType<SceneText>(Assert.Single(scene.Blocks));
        Assert.DoesNotContain("not-a-color", text.Markup, StringComparison.Ordinal);
        Assert.Contains("Шёпот:", text.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Compose_ArtBlock_ResolvedThroughLocator_MissingBecomesPlaceholder()
    {
        var story = Story();
        var locator = new StubLocator(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["hall"] = "|| || ||",
        });
        var node = new Node("s", "Локация", "", [], [
            new SceneDirective(SceneDirectiveKind.Art, "hall"),
            new SceneDirective(SceneDirectiveKind.Art, "missing"),
        ]);

        var scene = SceneComposer.Compose(node, story, locator);

        Assert.Equal(2, scene.Blocks.Count);
        Assert.Equal("|| || ||", Assert.IsType<SceneArt>(scene.Blocks[0]).Ascii);
        var placeholder = Assert.IsType<SceneText>(scene.Blocks[1]);
        Assert.Contains("недоступен", placeholder.Markup, StringComparison.Ordinal);
        Assert.Contains("missing", placeholder.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Compose_TextAroundArt_SplitIntoBlocks()
    {
        var story = Story();
        var node = new Node("s", "Локация", "", [], [
            new Paragraph("До арта."),
            new SceneDirective(SceneDirectiveKind.Art, "hall"),
            new Paragraph("После арта."),
        ]);
        var locator = new StubLocator(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["hall"] = "|| || ||",
        });

        var scene = SceneComposer.Compose(node, story, locator);

        Assert.Equal(3, scene.Blocks.Count);
        Assert.IsType<SceneText>(scene.Blocks[0]);
        Assert.IsType<SceneArt>(scene.Blocks[1]);
        Assert.IsType<SceneText>(scene.Blocks[2]);
    }

    [Fact]
    public void Compose_ThemeDirective_ReturnsThemeName()
    {
        var story = Story();
        var node = new Node("s", "Локация", "", [], [
            new SceneDirective(SceneDirectiveKind.Theme, "danger"),
            new Paragraph("Текст."),
        ]);

        var scene = SceneComposer.Compose(node, story, null);

        Assert.Equal("danger", scene.ThemeName);
    }

    [Fact]
    public void ResolveAccent_KnownThemes_MapToColors()
    {
        Assert.Equal(SceneComposer.DefaultAccent, SceneComposer.ResolveAccent(null));
        Assert.Equal(SceneComposer.DefaultAccent, SceneComposer.ResolveAccent("default"));
        Assert.Equal("red", SceneComposer.ResolveAccent("danger"));
        Assert.Equal("green", SceneComposer.ResolveAccent("calm"));
        Assert.Equal(SceneComposer.DefaultAccent, SceneComposer.ResolveAccent("unknown"));
    }
}
