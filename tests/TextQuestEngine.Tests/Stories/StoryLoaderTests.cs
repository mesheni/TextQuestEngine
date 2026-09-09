using System.Text.Json;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Script;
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
    /// Load по расширению .story: файл разбирается сценариным парсером,
    /// ошибка разбора приходит как StoryScriptException с координатами.
    /// </summary>
    [Fact]
    public void Load_WithStoryExtension_ParsesScriptFormat()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tqe-test-{Guid.NewGuid():N}.story");
        try
        {
            File.WriteAllText(path, "story script-demo \"Скрипт\"\n\nn1:\n    Тело.\n    * Идти -> n1\n");

            var story = _loader.Load(path);

            Assert.Equal("script-demo", story.StringId);
            Assert.Equal("Скрипт", story.Title);
            Assert.Equal("n1", story.StartNodeId);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Синтаксическая ошибка в .story-файле: StoryScriptException, в сообщении имя файла и место.
    /// </summary>
    [Fact]
    public void Load_WithBrokenScript_ThrowsStoryScriptExceptionWithLocation()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tqe-test-{Guid.NewGuid():N}.story");
        try
        {
            File.WriteAllText(path, "n1:\n    * Выбор без цели\n");

            var exception = Assert.Throws<StoryScriptException>(() => _loader.Load(path));

            Assert.Contains(Path.GetFileName(path), exception.Message, StringComparison.Ordinal);
            Assert.Equal(2, exception.Line);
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

    /// <summary>
    /// Составные условия all/any/not десериализуются рекурсивно, включая вложенность произвольной глубины.
    /// </summary>
    [Fact]
    public void LoadFromJson_CompositeConditions_DeserializeRecursively()
    {
        const string json = """
            {
              "id": "demo", "title": "T", "author": "a", "startNodeId": "n1",
              "nodes": {
                "n1": {
                  "title": "S", "body": "B",
                  "choices": [
                    {
                      "label": "L", "target": "n2",
                      "condition": {
                        "$type": "all",
                        "conditions": [
                          { "$type": "flagIsSet", "flag": "lit" },
                          {
                            "$type": "any",
                            "conditions": [
                              { "$type": "hasItem", "item": "key" },
                              { "$type": "not", "condition": { "$type": "varLt", "var": "fear", "value": 3 } }
                            ]
                          }
                        ]
                      }
                    }
                  ]
                },
                "n2": { "title": "End", "body": "B", "choices": [] }
              }
            }
            """;

        var story = _loader.LoadFromJson(json);

        var condition = story.Nodes["n1"].Choices[0].Condition;
        var all = Assert.IsType<All>(condition);
        var flagIsSet = Assert.IsType<FlagIsSet>(Assert.Single(all.Conditions, c => c is FlagIsSet));
        Assert.Equal("lit", flagIsSet.Flag);

        var any = Assert.IsType<Any>(Assert.Single(all.Conditions, c => c is Any));
        var hasItem = Assert.IsType<HasItem>(Assert.Single(any.Conditions, c => c is HasItem));
        Assert.Equal("key", hasItem.Item);

        var not = Assert.IsType<Not>(Assert.Single(any.Conditions, c => c is Not));
        Assert.Equal(3, Assert.IsType<VarLt>(not.Condition).Value);
    }
}
