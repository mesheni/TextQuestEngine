using TextQuestEngine.Stories.Loading;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты StoryCatalog: сканирование stories/&lt;Name&gt;/story.story (и legacy story.json),
/// пропуск битых сценариев в Failures, конфликт форматов, сортировка по названию.
/// </summary>
public class StoryCatalogTests
{
    private readonly StoryCatalog _catalog = new();

    private const string LegacyAlpha = """
        {
          "id": "alpha", "title": "Alpha", "author": "a", "startNodeId": "s",
          "nodes": {
            "s": { "title": "S", "body": "B", "choices": [] }
          }
        }
        """;

    private const string LegacyBeta = """
        {
          "id": "beta", "title": "Beta", "author": "b", "startNodeId": "s",
          "nodes": {
            "s": { "title": "S", "body": "B", "choices": [] }
          }
        }
        """;

    private const string LegacyWithMissingStart = """
        {
          "id": "broken-start", "title": "Broken", "author": "a", "startNodeId": "missing",
          "nodes": {
            "s": { "title": "S", "body": "B", "choices": [] }
          }
        }
        """;

    private const string ScriptAlpha = """
        story alpha "Alpha" by "a"

        s:
            B.
        """;

    private const string ScriptBeta = """
        story beta "Beta" by "b"

        s:
            B.
        """;

    private const string ScriptBroken = """
        story broken "Broken"

        s:
            * Выбор без цели
        """;

    private static string TempRoot()
        => Path.Combine(Path.GetTempPath(), $"tqe-catalog-{Guid.NewGuid():N}");

    private static string WriteFile(string root, string folder, string fileName, string content)
    {
        var dir = Path.Combine(root, folder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private static string WriteLegacyJson(string root, string folder, string json)
        => WriteFile(root, folder, StoryCatalog.LegacyStoryFileName, json);

    private static string WriteScript(string root, string folder, string script)
        => WriteFile(root, folder, StoryCatalog.StoryFileName, script);

    private static void Cleanup(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Discover_TwoValidScripts_SortedByTitleWithStringIds()
    {
        var root = TempRoot();
        try
        {
            // Beta записана первой: сортировка по Title должна поставить Alpha вперёд.
            WriteScript(root, "zeta", ScriptBeta);
            WriteScript(root, "alpha", ScriptAlpha);

            var result = _catalog.Discover(root);

            Assert.Empty(result.Failures);
            Assert.Equal(2, result.Stories.Count);
            Assert.Equal("Alpha", result.Stories[0].Story.Title);
            Assert.Equal("Beta", result.Stories[1].Story.Title);
            Assert.Equal("alpha", result.Stories[0].Story.StringId);
            Assert.Equal(
                Path.Combine(root, "alpha", StoryCatalog.StoryFileName),
                result.Stories[0].SourcePath);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Discover_LegacyJsonStories_AreStillDiscovered()
    {
        var root = TempRoot();
        try
        {
            WriteLegacyJson(root, "alpha", LegacyAlpha);

            var result = _catalog.Discover(root);

            Assert.Empty(result.Failures);
            Assert.Single(result.Stories);
            Assert.Equal("Alpha", result.Stories[0].Story.Title);
            Assert.Equal(
                Path.Combine(root, "alpha", StoryCatalog.LegacyStoryFileName),
                result.Stories[0].SourcePath);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Discover_BothFormatsInOneFolder_GoesToFailure()
    {
        var root = TempRoot();
        try
        {
            WriteScript(root, "both", ScriptAlpha);
            WriteLegacyJson(root, "both", LegacyBeta);

            var result = _catalog.Discover(root);

            Assert.Empty(result.Stories);
            var failure = Assert.Single(result.Failures);
            Assert.Contains("оставьте один формат", failure, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Discover_BrokenJsonAndValidationError_GoToFailuresWithPaths()
    {
        var root = TempRoot();
        try
        {
            var brokenJsonPath = WriteLegacyJson(root, "broken", "{ not valid json");
            var invalidPath = WriteLegacyJson(root, "invalid", LegacyWithMissingStart);

            var result = _catalog.Discover(root);

            Assert.Empty(result.Stories);
            Assert.Equal(2, result.Failures.Count);
            Assert.Contains(result.Failures, failure => failure.StartsWith(brokenJsonPath + ":", StringComparison.Ordinal));
            Assert.Contains(result.Failures, failure => failure.StartsWith(invalidPath + ":", StringComparison.Ordinal));
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Discover_BrokenScript_GoesToFailureWithLineInfo()
    {
        var root = TempRoot();
        try
        {
            var brokenPath = WriteScript(root, "broken", ScriptBroken);
            WriteScript(root, "alpha", ScriptAlpha);

            var result = _catalog.Discover(root);

            Assert.Single(result.Stories);
            var failure = Assert.Single(result.Failures);
            Assert.StartsWith(brokenPath + ":", failure, StringComparison.Ordinal);
            Assert.Contains("(4,5)", failure, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Discover_MixedRoot_ValidStoriesSurviveBrokenOnes()
    {
        var root = TempRoot();
        try
        {
            WriteLegacyJson(root, "broken", "{ not valid json");
            WriteScript(root, "alpha", ScriptAlpha);

            var result = _catalog.Discover(root);

            Assert.Single(result.Stories);
            Assert.Single(result.Failures);
            Assert.Equal("Alpha", result.Stories[0].Story.Title);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Discover_SubdirWithoutStoryFile_IsSkippedSilently()
    {
        var root = TempRoot();
        try
        {
            WriteScript(root, "alpha", ScriptAlpha);
            Directory.CreateDirectory(Path.Combine(root, "no-story-here"));
            Directory.CreateDirectory(Path.Combine(root, ".saves"));

            var result = _catalog.Discover(root);

            Assert.Empty(result.Failures);
            Assert.Single(result.Stories);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Discover_NonexistentRoot_ReturnsEmptyWithoutFailures()
    {
        var result = _catalog.Discover(Path.Combine(Path.GetTempPath(), $"tqe-missing-{Guid.NewGuid():N}"));

        Assert.Empty(result.Stories);
        Assert.Empty(result.Failures);
    }
}
