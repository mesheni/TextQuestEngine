using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Валидация сцены: неизвестные спикеры @say и темы @theme — ошибки,
/// дубликаты персонажей и плохие цвета — ошибки, отсутствующие ассеты — предупреждения
/// (только когда известна папка истории).
/// </summary>
public class SceneValidationTests
{
    private static StoryDocument Story(params Node[] nodes)
        => new(
            Guid.NewGuid(),
            "Демо",
            "",
            nodes[0].Id,
            nodes.ToDictionary(node => node.Id, node => node, StringComparer.Ordinal));

    private static Node Node(string id, params SceneElement[] scene)
        => new(id, id, "Тело.", [], scene.Length > 0 ? scene : null);

    [Fact]
    public void Validate_UnknownSpeaker_IsError()
    {
        var story = Story(Node("s", new Say("nobody", "Привет.")));

        var report = new StoryValidator().Validate(story);

        Assert.Contains(report.Errors, error =>
            error.Level == ValidationErrorLevel.Error
            && error.Message.Contains("'nobody'", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_KnownSpeaker_NoError()
    {
        var story = new StoryDocument(
            Guid.NewGuid(), "Демо", "", "s",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["s"] = Node("s", new Say("w", "Привет.")),
            },
            StringId: "",
            Characters: [new Character("w", "Шёпот")]);

        var report = new StoryValidator().Validate(story);

        Assert.DoesNotContain(report.Errors, error => error.Message.Contains("Шёпот", StringComparison.Ordinal));
        Assert.False(report.HasErrors);
    }

    [Fact]
    public void Validate_UnknownTheme_IsError()
    {
        var story = Story(Node("s", new SceneDirective(SceneDirectiveKind.Theme, "cyberpunk")));

        var report = new StoryValidator().Validate(story);

        Assert.Contains(report.Errors, error =>
            error.Level == ValidationErrorLevel.Error
            && error.Message.Contains("неизвестная тема 'cyberpunk'", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_KnownThemes_Pass()
    {
        var story = Story(
            Node("s", new SceneDirective(SceneDirectiveKind.Theme, "danger")),
            Node("t", new SceneDirective(SceneDirectiveKind.Theme, "default")));

        var report = new StoryValidator().Validate(story);

        Assert.DoesNotContain(report.Errors, error => error.Message.Contains("тема", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_DuplicateCharacter_IsError()
    {
        var story = new StoryDocument(
            Guid.NewGuid(), "Демо", "", "s",
            new Dictionary<string, Node>(StringComparer.Ordinal) { ["s"] = Node("s") },
            StringId: "",
            Characters: [new Character("w", "Один"), new Character("w", "Два")]);

        var report = new StoryValidator().Validate(story);

        Assert.Contains(report.Errors, error =>
            error.Level == ValidationErrorLevel.Error
            && error.Message.Contains("определён дважды", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("not-a-color!")]
    [InlineData("bg nonexisting")]
    public void Validate_InvalidCharacterColor_IsError(string color)
    {
        var story = new StoryDocument(
            Guid.NewGuid(), "Демо", "", "s",
            new Dictionary<string, Node>(StringComparer.Ordinal) { ["s"] = Node("s") },
            StringId: "",
            Characters: [new Character("w", "Шёпот", color)]);

        var report = new StoryValidator().Validate(story);

        Assert.Contains(report.Errors, error =>
            error.Level == ValidationErrorLevel.Error
            && error.Message.Contains("невалидный цвет", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ValidCharacterColors_Pass()
    {
        var story = new StoryDocument(
            Guid.NewGuid(), "Демо", "", "s",
            new Dictionary<string, Node>(StringComparer.Ordinal) { ["s"] = Node("s") },
            StringId: "",
            Characters: [new Character("w", "Шёпот", "purple"), new Character("g", "Призрак", "#5F9EA0")]);

        var report = new StoryValidator().Validate(story);

        Assert.DoesNotContain(report.Errors, error => error.Message.Contains("цвет", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_MissingAssets_AreWarnings_OnlyWithStoryDir()
    {
        var story = Story(
            Node("s",
                new SceneDirective(SceneDirectiveKind.Art, "no_such_art"),
                new SceneDirective(SceneDirectiveKind.Music, "no_such_track"),
                new SceneDirective(SceneDirectiveKind.Sound, "no_such_sfx"),
                new SceneDirective(SceneDirectiveKind.Music, "stop")));

        // Без storyDir файлы не проверяются — предупреждений об ассетах нет.
        var withoutDir = new StoryValidator().Validate(story);
        Assert.DoesNotContain(withoutDir.Errors, error => error.Warning == WarningLevel.MissingAsset);

        // С пустой папкой все три ассета отсутствуют — три предупреждения.
        var dir = Path.Combine(Path.GetTempPath(), $"tqe-val-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var withDir = new StoryValidator().Validate(story, dir);
            var missing = withDir.Errors.Where(error => error.Warning == WarningLevel.MissingAsset).ToList();
            Assert.Equal(3, missing.Count);
            Assert.All(missing, error => Assert.Equal(ValidationErrorLevel.Warning, error.Level));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Validate_PresentAssets_NoWarnings()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"tqe-val-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(dir, "art"));
        Directory.CreateDirectory(Path.Combine(dir, "audio"));
        try
        {
            File.WriteAllText(Path.Combine(dir, "art", "hall.txt"), "арт");
            File.WriteAllText(Path.Combine(dir, "audio", "theme.mp3"), "не настоящий mp3 — важен факт существования");

            var story = Story(Node(
                "s",
                new SceneDirective(SceneDirectiveKind.Art, "hall"),
                new SceneDirective(SceneDirectiveKind.Music, "theme")));

            var report = new StoryValidator().Validate(story, dir);

            Assert.DoesNotContain(report.Errors, error => error.Warning == WarningLevel.MissingAsset);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
