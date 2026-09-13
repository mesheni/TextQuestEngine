using TextQuestEngine;
using Xunit;

namespace TextQuestEngine.Tests.Core;

/// <summary>
/// Тесты CliOptions: дефолты, регистронезависимость, защита от «--story --plain»
/// (раньше флаг проглатывался как значение пути).
/// </summary>
public class CliOptionsTests
{
    private const string DefaultSaves = "default-saves";

    private static CliOptions Parse(params string[] args)
        => CliOptions.Parse(args, DefaultSaves);

    [Fact]
    public void Parse_NoArgs_StoryPathIsNullForMenuMode()
    {
        var cli = Parse();

        Assert.Null(cli.StoryPath);
        Assert.Equal(DefaultSaves, cli.SavesDir);
        Assert.False(cli.NoTypewriter);
        Assert.False(cli.Plain);
        Assert.False(cli.Help);
    }

    [Theory]
    [InlineData("--story", "custom.json")]
    [InlineData("--STORY", "custom.json")]
    [InlineData("--Story", "custom.json")]
    public void Parse_StoryPath_IsCaseInsensitiveAndSet(params string[] args)
    {
        var cli = Parse(args);

        Assert.Equal("custom.json", cli.StoryPath);
    }

    [Fact]
    public void Parse_SavesDir_OverridesDefault()
    {
        var cli = Parse("--saves-dir", "C:/saves");

        Assert.Equal("C:/saves", cli.SavesDir);
    }

    [Fact]
    public void Parse_Flags_SetCorrespondingOptions()
    {
        var cli = Parse("--no-typewriter", "--no-audio", "--plain");

        Assert.True(cli.NoTypewriter);
        Assert.True(cli.NoAudio);
        Assert.True(cli.Plain);
    }

    [Fact]
    public void Parse_ValueOptionFollowedByFlag_DoesNotSwallowFlag()
    {
        // QA failure: раньше Array.IndexOf брал следующий элемент как значение без оглядки
        // на «--» и «--story --plain» съедал флаг.
        var cli = Parse("--story", "x.json", "--plain");

        Assert.Equal("x.json", cli.StoryPath);
        Assert.True(cli.Plain);
    }

    [Fact]
    public void Parse_TrailingValueOptionWithoutValue_LeavesStoryPathNull()
    {
        var cli = Parse("--plain", "--story");

        Assert.Null(cli.StoryPath);
        Assert.True(cli.Plain);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("--HELP")]
    [InlineData("-h")]
    public void Parse_Help_SetsHelpFlag(params string[] args)
    {
        var cli = Parse(args);

        Assert.True(cli.Help);
    }

    [Fact]
    public void Parse_AllOptionsTogether()
    {
        var cli = Parse("--story", "a.json", "--saves-dir", "s", "--no-typewriter", "--plain");

        Assert.Equal("a.json", cli.StoryPath);
        Assert.Equal("s", cli.SavesDir);
        Assert.True(cli.NoTypewriter);
        Assert.True(cli.Plain);
    }

    [Fact]
    public void Parse_SettingsPath_IsSetAndCaseInsensitive()
    {
        var cli = Parse("--Settings", "my/settings.json");

        Assert.Equal("my/settings.json", cli.SettingsPath);
    }

    [Fact]
    public void Parse_TrailingSettingsWithoutValue_LeavesPathNull()
    {
        var cli = Parse("--settings");

        Assert.Null(cli.SettingsPath);
    }
}
