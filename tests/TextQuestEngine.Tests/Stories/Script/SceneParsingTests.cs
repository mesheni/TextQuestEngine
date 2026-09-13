using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Script;
using Xunit;

namespace TextQuestEngine.Tests.Stories.Script;

/// <summary>
/// Тесты сценарных элементов .story: директива character, директивы тела узла
/// (@music/@sound/@art/@theme/@say), порядок абзацев вокруг директив, ошибки с координатами.
/// </summary>
public class SceneParsingTests
{
    private readonly StoryScriptParser _parser = new();

    private static Node ParseSingleNode(string source)
    {
        var story = new StoryScriptParser().Parse(source, "demo.story");
        return Assert.Single(story.Nodes.Values);
    }

    [Fact]
    public void Parse_CharacterDirectives_BuildCharacters()
    {
        var story = _parser.Parse(
            """
            story demo "Демо"
            character whisper "Шёпот" color=purple
            character gate "Врата"
            start s

            s:
                Тело.
            """,
            "demo.story");

        Assert.Equal(
        [
            new Character("whisper", "Шёпот", "purple"),
            new Character("gate", "Врата", null),
        ], story.Characters);
    }

    [Fact]
    public void Parse_HexColorCharacter_Parsed()
    {
        var story = _parser.Parse(
            """
            character ghost "Призрак" color=#5F9EA0
            start s

            s:
                Тело.
            """,
            "demo.story");

        var character = Assert.Single(story.Characters!);
        Assert.Equal("#5F9EA0", character.Color);
    }

    [Fact]
    public void Parse_DuplicateCharacter_Throws()
    {
        var ex = Assert.Throws<StoryScriptException>(() => _parser.Parse(
            """
            character w "Один"
            character w "Два"
            start s

            s:
                Тело.
            """));

        Assert.Contains("персонаж 'w' уже определён", ex.Message);
    }

    [Fact]
    public void Parse_SceneDirectives_KeepOrder()
    {
        var node = ParseSingleNode(
            """
            start s

            s:
                @theme danger
                @music main_theme
                Первый абзац.
                @art hall
                Второй абзац.
                @say w "Реплика."
                Третий абзац.
                @sound door_creak
            """);

        Assert.Equal(
            [
                new SceneDirective(SceneDirectiveKind.Theme, "danger"),
                new SceneDirective(SceneDirectiveKind.Music, "main_theme"),
                new Paragraph("Первый абзац."),
                new SceneDirective(SceneDirectiveKind.Art, "hall"),
                new Paragraph("Второй абзац."),
                new Say("w", "Реплика."),
                new Paragraph("Третий абзац."),
                new SceneDirective(SceneDirectiveKind.Sound, "door_creak"),
            ], node.Scene);
    }

    [Fact]
    public void Parse_MusicStopAndParagraphSeparation()
    {
        var node = ParseSingleNode(
            """
            end "Финал":
                @music stop
                Тишина.
            """);

        Assert.Equal(
            [
                new SceneDirective(SceneDirectiveKind.Music, "stop"),
                new Paragraph("Тишина."),
            ], node.Scene);
    }

    /// <summary>Директива разрывает абзац: строки до и после — разные Paragraph, а Body по-прежнему собирается.</summary>
    [Fact]
    public void Parse_DirectiveSplitsParagraphs_BodyPreserved()
    {
        var node = ParseSingleNode(
            """
            start s

            s:
                Первый абзац
                в две строки.
                @theme danger
                Второй абзац.
            """);

        Assert.Equal(
            [
                new Paragraph("Первый абзац\nв две строки."),
                new SceneDirective(SceneDirectiveKind.Theme, "danger"),
                new Paragraph("Второй абзац."),
            ], node.Scene);
        Assert.Equal("Первый абзац\nв две строки.\n\nВторой абзац.", node.Body);
    }

    [Fact]
    public void Parse_SayLine_RequiresQuotedText()
    {
        var ex = Assert.Throws<StoryScriptException>(() => _parser.Parse(
            """
            start s

            s:
                @say w Реплика без кавычек
            """));

        Assert.Contains("ожидается реплика персонажа в кавычках", ex.Message);
    }

    [Fact]
    public void Parse_UnknownDirective_Throws()
    {
        var ex = Assert.Throws<StoryScriptException>(() => _parser.Parse(
            """
            start s

            s:
                @flashbang
            """));

        Assert.Contains("неизвестная директива '@flashbang'", ex.Message);
    }

    [Fact]
    public void Parse_MusicWithoutArgument_Throws()
    {
        var ex = Assert.Throws<StoryScriptException>(() => _parser.Parse(
            """
            start s

            s:
                @music
            """));

        Assert.Contains("ожидалось имя ассета или 'stop'", ex.Message);
    }

    [Fact]
    public void Parse_DirectiveInsideEffectsBlock_ThrowsWithHint()
    {
        var ex = Assert.Throws<StoryScriptException>(() => _parser.Parse(
            """
            start s

            s:
                * Дальше -> t:
                    @music x

            t:
                Тело.
            """));

        Assert.Contains("директивы '@' допустимы только в теле узла", ex.Message);
    }

    [Fact]
    public void Parse_DirectiveAtTopLevel_ThrowsWithHint()
    {
        var ex = Assert.Throws<StoryScriptException>(() => _parser.Parse(
            """
            @theme danger
            start s

            s:
                Тело.
            """));

        Assert.Contains("директива '@' должна находиться внутри узла", ex.Message);
    }

    [Fact]
    public void Parse_SayBeforeChoice_OrderPreserved()
    {
        var story = _parser.Parse(
            """
            start s

            s:
                @say w "До выборов — можно."
                * Дальше -> t

            t:
                Тело.
            """);

        var node = story.Nodes["s"];
        Assert.Equal([new Say("w", "До выборов — можно.")], node.Scene);
        Assert.Single(node.Choices);
    }

    [Fact]
    public void Parse_NodeWithoutDirectives_SceneIsNull()
    {
        var node = ParseSingleNode(
            """
            start s

            s:
                Только текст.
            """);

        Assert.Null(node.Scene);
        Assert.Empty(node.SceneOrEmpty);
    }
}
