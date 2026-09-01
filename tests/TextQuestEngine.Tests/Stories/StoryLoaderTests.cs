using System.Text.Json;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты StoryLoader: десериализация v1-формата story.json (inline и из файла), failure-сценарии.
/// </summary>
public class StoryLoaderTests
{
    private readonly StoryLoader _loader = new();

    // Эталонный v1-пример из плана (T5): используется как референс для демо-истории в T13.
    private const string V1Json = """
        {
          "id": "demo", "title": "Test", "author": "test", "startNodeId": "n1",
          "nodes": {
            "n1": {
              "title": "Start", "body": "Вы стоите на перекрёстке. [bold]Воет ветер[/].",
              "choices": [
                {
                  "label": "Светлая тропa", "target": "n2",
                  "condition": { "$type": "flagIsSet", "flag": "lit" },
                  "effects": [ { "$type": "setFlag", "flag": "visited_path", "value": true } ]
                },
                { "label": "Ждать", "target": "n1" }
              ]
            },
            "n2": { "title": "End", "body": "Вы дошли.", "choices": [] }
          }
        }
        """;

    /// <summary>
    /// Загрузка v1-примера из JSON-строки: проверяются StartNodeId, метка и целевой узел выбора,
    /// полиморфный Condition (FlagIsSet) и полиморфный SideEffect (SetFlag).
    /// </summary>
    [Fact]
    public void LoadFromJson_V1Example_DeserializesStoryDocument()
    {
        var story = _loader.LoadFromJson(V1Json);

        Assert.Equal("n1", story.StartNodeId);
        Assert.Equal("demo", story.StringId);
        Assert.Equal(2, story.Nodes.Count);
        Assert.True(story.Nodes.ContainsKey("n1"));
        Assert.True(story.Nodes.ContainsKey("n2"));

        var firstChoice = story.Nodes["n1"].Choices[0];
        Assert.Equal("Светлая тропa", firstChoice.Label);
        Assert.Equal("n2", firstChoice.TargetNodeId);

        var condition = Assert.IsType<FlagIsSet>(firstChoice.Condition);
        Assert.Equal("lit", condition.Flag);

        var effect = Assert.IsType<SetFlag>(Assert.Single(firstChoice.SideEffects));
        Assert.Equal("visited_path", effect.Flag);
        Assert.True(effect.Value);

        // Второй выбор — без условия и без эффектов.
        var secondChoice = story.Nodes["n1"].Choices[1];
        Assert.Equal("Ждать", secondChoice.Label);
        Assert.Equal("n1", secondChoice.TargetNodeId);
        Assert.Null(secondChoice.Condition);
        Assert.Empty(secondChoice.SideEffects);
    }

    /// <summary>
    /// Загрузка того же v1-примера из временного файла через Load(jsonPath).
    /// </summary>
    [Fact]
    public void Load_FromTemporaryFile_DeserializesStoryDocument()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tqe-test-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, V1Json);

            var story = _loader.Load(path);

            Assert.Equal("n1", story.StartNodeId);
            Assert.Equal("Test", story.Title);
            Assert.IsType<FlagIsSet>(story.Nodes["n1"].Choices[0].Condition);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Повреждённый JSON бросает JsonException.
    /// </summary>
    [Fact]
    public void LoadFromJson_MalformedJson_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => _loader.LoadFromJson("{ not valid json"));
    }

    /// <summary>
    /// Отсутствие обязательного поля startNodeId бросает InvalidOperationException.
    /// </summary>
    [Fact]
    public void LoadFromJson_MissingStartNodeId_ThrowsInvalidOperationException()
    {
        const string json = """{ "id": "demo", "title": "T", "author": "a", "nodes": {} }""";

        Assert.Throws<InvalidOperationException>(() => _loader.LoadFromJson(json));
    }

    /// <summary>
    /// Неизвестный $type условия: STJ бросает JsonException, упоминающий дискриминатор.
    /// </summary>
    [Fact]
    public void LoadFromJson_UnknownConditionType_ThrowsJsonExceptionMentioningDiscriminator()
    {
        const string json = """
            {
              "id": "demo", "title": "T", "author": "a", "startNodeId": "n1",
              "nodes": {
                "n1": {
                  "title": "S", "body": "B",
                  "choices": [ { "label": "L", "target": "n2", "condition": { "$type": "bogusType", "flag": "x" } } ]
                }
              }
            }
            """;

        var exception = Assert.Throws<JsonException>(() => _loader.LoadFromJson(json));

        // STJ упоминает в сообщении тип дискриминатора и неизвестное значение.
        Assert.Contains("discriminator", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("bogusType", exception.Message, StringComparison.Ordinal);
    }
}
