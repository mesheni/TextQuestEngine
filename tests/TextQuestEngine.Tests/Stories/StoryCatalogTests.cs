using TextQuestEngine.Stories.Loading;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты StoryCatalog: сканирование stories/&lt;Name&gt;/story.json, пропуск битых сценариев
/// в Failures, сортировка по названию.
/// </summary>
public class StoryCatalogTests
{
    private readonly StoryCatalog _catalog = new();

    private const string StoryAlpha = """
        {
          "id": "alpha", "title": "Alpha", "author": "a", "startNodeId": "s",
          "nodes": {
            "s": { "title": "S", "body": "B", "choices": [] }
          }
        }
        """;

    private const string StoryBeta = """
        {
          "id": "beta", "title": "Beta", "author": "b", "startNodeId": "s",
          "nodes": {
            "s": { "title": "S", "body": "B", "choices": [] }
          }
        }
        """;

    private const string StoryWithMissingStart = """
        {
          "id": "broken-start", "title": "Broken", "author": "a", "startNodeId": "missing",
          "nodes": {
            "s": { "title": "S", "body": "B", "choices": [] }
          }
        }
        """;

    private static string TempRoot()
        => Path.Combine(Path.GetTempPath(), $"tqe-catalog-{Guid.NewGuid():N}");

    private static string WriteStory(string root, string folder, string json)
    {
        var dir = Path.Combine(root, folder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, StoryCatalog.StoryFileName);
        File.WriteAllText(path, json);
        return path;
    }

    private static void Cleanup(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Discover_TwoValidStories_SortedByTitleWithStringIds()
    {
        var root = TempRoot();
        try
        {
            // Beta записана первой: сортировка по Title должна поставить Alpha вперёд.
            WriteStory(root, "zeta", StoryBeta);
            WriteStory(root, "alpha", StoryAlpha);

            var result = _catalog.Discover(root);

            Assert.Empty(result.Failures);
            Assert.Equal(2, result.Stories.Count);
            Assert.Equal("Alpha", result.Stories[0].Story.Title);
            Assert.Equal("Beta", result.Stories[1].Story.Title);
            Assert.Equal("alpha", result.Stories[0].Story.StringId);
            Assert.Equal(
                Path.Combine(root, "alpha", "story.json"),
                result.Stories[0].SourcePath);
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
            var brokenJsonPath = WriteStory(root, "broken", "{ not valid json");
            var invalidPath = WriteStory(root, "invalid", StoryWithMissingStart);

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
    public void Discover_MixedRoot_ValidStoriesSurviveBrokenOnes()
    {
        var root = TempRoot();
        try
        {
            WriteStory(root, "broken", "{ not valid json");
            WriteStory(root, "alpha", StoryAlpha);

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
    public void Discover_SubdirWithoutStoryJson_IsSkippedSilently()
    {
        var root = TempRoot();
        try
        {
            WriteStory(root, "alpha", StoryAlpha);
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
