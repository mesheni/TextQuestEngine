using System.Text.Json;
using TextQuestEngine.Core;
using TextQuestEngine.Core.Saving;
using Xunit;

namespace TextQuestEngine.Tests.Core;

/// <summary>
/// Тесты SaveManager: round-trip GameState, схема v1, слоты, failure-сценарии.
/// </summary>
public class SaveManagerTests
{
    private const string StoryId = "7d1b3f6e-4f28-4fae-bf3f-3a63f3e4c101";

    private static readonly JsonSerializerOptions CamelCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static (SaveManager Manager, string Root) CreateManager(string storyId = StoryId)
    {
        var root = Path.Combine(Path.GetTempPath(), $"tqe-saves-{Guid.NewGuid():N}");
        return (new SaveManager(root, storyId), root);
    }

    /// <summary>Удаляет временный корень, если он был создан (Save создаёт директории, Load — нет).</summary>
    private static void Cleanup(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static GameState SampleState()
        => GameState.Initial("start")
            .MarkVisited("start")
            .Goto("cave")
            .SetFlag("lit", true)
            .SetVar("torch", 3)
            .AddItem("lantern");

    /// <summary>
    /// Round-trip GameState: загруженное состояние структурно равно сохранённому (ValueComparer).
    /// </summary>
    [Fact]
    public void Save_ThenLoad_RoundTripsGameState()
    {
        var (manager, root) = CreateManager();
        try
        {
            var state = SampleState();

            manager.Save(state, "slot1");

            var loaded = manager.Load("slot1");

            Assert.NotNull(loaded);
            Assert.Equal(state, loaded, GameState.ValueComparer);
            Assert.Equal("cave", loaded!.CurrentNodeId);
            Assert.True(loaded.Flags["lit"]);
            Assert.Contains("lantern", loaded.Inventory);
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// Снимок записывается со схемой v1 и корректными метаданными.
    /// </summary>
    [Fact]
    public void Save_WritesSchemaVersion1Snapshot()
    {
        var (manager, root) = CreateManager();
        try
        {
            manager.Save(SampleState(), "slot1");

            var path = Path.Combine(root, StoryId, "slot1.json");
            Assert.True(File.Exists(path));

            var json = File.ReadAllText(path);
            Assert.Contains("\"schemaVersion\": 1", json, StringComparison.Ordinal);

            var snapshot = JsonSerializer.Deserialize<SaveSnapshotV1>(json, CamelCaseOptions);
            Assert.NotNull(snapshot);
            Assert.Equal(1, snapshot!.SchemaVersion);
            Assert.Equal(StoryId, snapshot.StoryId);
            Assert.Equal("cave", snapshot.State!.CurrentNodeId);
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// Сохранённые слоты видны в ListSlots.
    /// </summary>
    [Fact]
    public void ListSlots_ReturnsSavedSlots()
    {
        var (manager, root) = CreateManager();
        try
        {
            manager.Save(SampleState(), "b");
            manager.Save(SampleState(), "a");

            var slots = manager.ListSlots();

            Assert.Equal(new[] { "a", "b" }, slots);
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// Delete убирает файл слота; повторный Delete — no-op.
    /// </summary>
    [Fact]
    public void Delete_RemovesSlotFile()
    {
        var (manager, root) = CreateManager();
        try
        {
            manager.Save(SampleState(), "a");

            manager.Delete("a");

            Assert.Empty(manager.ListSlots());
            Assert.False(File.Exists(Path.Combine(root, StoryId, "a.json")));

            // Повторное удаление несуществующего слота — no-op без исключений.
            manager.Delete("a");
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// QA failure: Load несуществующего слота бросает FileNotFoundException.
    /// </summary>
    [Fact]
    public void Load_NonexistentSlot_ThrowsFileNotFoundException()
    {
        var (manager, root) = CreateManager();
        try
        {
            Assert.Throws<FileNotFoundException>(() => manager.Load("nonexistent"));
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// QA failure: загрузка слота с чужим StoryId бросает InvalidOperationException.
    /// Сценарий: файл снимка с чужим storyId попал в директорию этой истории (скопирован/подменён).
    /// </summary>
    [Fact]
    public void Load_ForeignStoryId_ThrowsInvalidOperationException()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tqe-saves-{Guid.NewGuid():N}");
        try
        {
            var manager = new SaveManager(root, StoryId);
            Directory.CreateDirectory(Path.Combine(root, StoryId));
            File.WriteAllText(
                Path.Combine(root, StoryId, "slot1.json"),
                """{ "schemaVersion": 1, "storyId": "99999999-8888-7777-6666-555555555555", "savedAt": "2026-08-08T00:00:00Z", "state": { "currentNodeId": "n1", "visited": [], "flags": {}, "vars": {}, "inventory": [] } }""");

            Assert.Throws<InvalidOperationException>(() => manager.Load("slot1"));
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// Относительный savesRoot разрешается против AppContext.BaseDirectory (не cwd).
    /// </summary>
    [Fact]
    public void Save_RelativeSavesRoot_ResolvesAgainstAppContextBaseDirectory()
    {
        var relativeRoot = Path.Combine("tqe-saves-relative", Guid.NewGuid().ToString("N"));
        var manager = new SaveManager(relativeRoot, StoryId);
        var expectedPath = Path.Combine(AppContext.BaseDirectory, relativeRoot, StoryId, "slot1.json");
        try
        {
            manager.Save(SampleState(), "slot1");

            Assert.True(File.Exists(expectedPath));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(expectedPath)!, recursive: true);
        }
    }

    /// <summary>
    /// QA: имя слота с обходом каталога («..», разделители путей) отклоняется —
    /// иначе слот мог бы записаться за пределы директории истории.
    /// </summary>
    [Theory]
    [InlineData("../escape")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData(" ")]
    public void Save_InvalidSlotName_ThrowsArgumentException(string slotName)
    {
        var (manager, root) = CreateManager();
        try
        {
            Assert.Throws<ArgumentException>(() => manager.Save(SampleState(), slotName));
            Assert.Throws<ArgumentException>(() => manager.Load(slotName));
            Assert.Throws<ArgumentException>(() => manager.Delete(slotName));
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// QA: слот с несовместимой версией схемы (будущая v2) отклоняется с внятной ошибкой,
    /// а не молча десериализуется с null-полями.
    /// </summary>
    [Fact]
    public void Load_UnsupportedSchemaVersion_ThrowsInvalidOperationException()
    {
        var (manager, root) = CreateManager();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, StoryId));
            File.WriteAllText(
                Path.Combine(root, StoryId, "future.json"),
                """{ "schemaVersion": 2, "storyId": "7d1b3f6e-4f28-4fae-bf3f-3a63f3e4c101", "savedAt": "2026-08-08T00:00:00Z", "state": { "currentNodeId": "n1", "visited": [], "flags": {}, "vars": {}, "inventory": [] } }""");

            var exception = Assert.Throws<InvalidOperationException>(() => manager.Load("future"));

            Assert.Contains("схему v2", exception.Message, StringComparison.Ordinal);
            Assert.Contains("v1", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// Атомарная запись: после Save не остаётся временного файла (temp + Move, не WriteAllText).
    /// </summary>
    [Fact]
    public void Save_LeavesNoTempFileBehind()
    {
        var (manager, root) = CreateManager();
        try
        {
            manager.Save(SampleState(), "slot1");

            var directory = Path.Combine(root, StoryId);
            Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp"));
            Assert.Single(Directory.EnumerateFiles(directory, "*.json"));
        }
        finally
        {
            Cleanup(root);
        }
    }
}
