using System.Reflection;
using System.Text.Json;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Эквивалентность форматов: story.story (сценарный формат) и legacy story.json демо-истории
/// «Фонарь» описывают одну и ту же модель StoryDocument. Составные части сравниваются
/// в сериализованном виде (полиморфная STJ-запись детерминирована).
/// Эффекты нормализуются: Goto, чья цель совпадает с target выбора, избыточен и не пишется
/// сценарием — в JSON демо он был чисто как демонстрация функции.
/// </summary>
public class TheLanternEquivalenceTests
{
    private const string ManifestName = "TextQuestEngine.Tests.TestData.lantern_v1.json";

    private static readonly string StoryScriptPath =
        Path.Combine(AppContext.BaseDirectory, "stories", "TheLantern", "story.story");

    private static readonly JsonSerializerOptions CompareOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void ScriptAndLegacyJson_ProduceSameStoryDocument()
    {
        var fromJson = new StoryLoader().LoadFromJson(ReadEmbeddedLegacyJson());
        var fromScript = new StoryLoader().Load(StoryScriptPath);

        Assert.Equal(fromJson.Id, fromScript.Id);
        Assert.Equal(fromJson.StringId, fromScript.StringId);
        Assert.Equal(fromJson.Title, fromScript.Title);
        Assert.Equal(fromJson.Author, fromScript.Author);
        Assert.Equal(fromJson.StartNodeId, fromScript.StartNodeId);
        Assert.Equal(fromJson.Nodes.Keys, fromScript.Nodes.Keys);

        foreach (var (nodeId, expectedNode) in fromJson.Nodes)
        {
            var actualNode = fromScript.Nodes[nodeId];
            Assert.Equal(expectedNode.Title, actualNode.Title);
            Assert.Equal(expectedNode.Body, actualNode.Body);
            Assert.Equal(expectedNode.Choices.Count, actualNode.Choices.Count);

            for (var i = 0; i < expectedNode.Choices.Count; i++)
            {
                var expectedChoice = expectedNode.Choices[i];
                var actualChoice = actualNode.Choices[i];
                Assert.Equal(expectedChoice.Label, actualChoice.Label);
                Assert.Equal(expectedChoice.TargetNodeId, actualChoice.TargetNodeId);
                Assert.Equal(Serialize(expectedChoice.Condition), Serialize(actualChoice.Condition));
                Assert.Equal(
                    Serialize(Normalize(expectedChoice)),
                    Serialize(Normalize(actualChoice)));
            }
        }
    }

    /// <summary>Goto-эффекты, дублирующие target выбора, избыточны — исключаются из сравнения.</summary>
    private static IReadOnlyList<SideEffect> Normalize(Choice choice)
        => choice.SideEffects
            .Where(effect => effect is not Goto gotoEffect || gotoEffect.TargetNodeId != choice.TargetNodeId)
            .ToList();

    private static string Serialize<T>(T value)
        => JsonSerializer.Serialize(value, typeof(T), CompareOptions);

    private static string ReadEmbeddedLegacyJson()
    {
        var manifestNames = Assembly.GetExecutingAssembly().GetManifestResourceNames();
        var name = Assert.Single(manifestNames, candidate => candidate.EndsWith(ManifestName, StringComparison.Ordinal));
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
