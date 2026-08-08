using Xunit;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты типов story-модели: конструирование StoryDocument через record'ы и with-выражения,
/// а также guard-проверки.
/// </summary>
public class ModelTests
{
    /// <summary>
    /// Конструирует 3-узловый StoryDocument через record'ы и with-выражение и проверяет
    /// StartNodeId документа и TargetNodeId выбора.
    /// </summary>
    [Fact]
    public void StoryDocument_ThreeNodeGraph_KeepsStartNodeIdAndChoiceTarget()
    {
        var nodes = new Dictionary<string, Node>
        {
            ["start"] = new Node(
                Id: "start",
                Title: "Пробуждение",
                Body: "Ты открываешь глаза в тёмной комнате. В углу мерцает фонарь.",
                Choices:
                [
                    new Choice(
                        label: "Взять фонарь и выйти в коридор",
                        targetNodeId: "corridor",
                        condition: null,
                        sideEffects: [new AddItem("Фонарь")]),
                ]),
            ["corridor"] = new Node(
                Id: "corridor",
                Title: "Коридор",
                Body: "Коридор пуст. В конце — тяжёлая дверь.",
                Choices:
                [
                    new Choice(
                        label: "Открыть дверь",
                        targetNodeId: "exit",
                        condition: new HasItem("Фонарь"),
                        sideEffects: []),
                ]),
            ["exit"] = new Node(
                Id: "exit",
                Title: "Выход",
                Body: "Свежий воздух. Свобода!",
                Choices: []),
        };

        var story = new StoryDocument(
            Id: Guid.NewGuid(),
            Title: "Фонарь",
            Author: "Тест",
            StartNodeId: "start",
            Nodes: nodes);

        var firstChoice = story.Nodes["start"].Choices[0];
        var corridorChoice = story.Nodes["corridor"].Choices[0];

        Assert.Equal("start", story.StartNodeId);
        Assert.Equal("corridor", firstChoice.TargetNodeId);
        Assert.Equal("exit", corridorChoice.TargetNodeId);

        // Иммутабельность: with-выражение создаёт новый документ, исходный не меняется.
        var continued = story with { StartNodeId = "corridor" };

        Assert.Equal("corridor", continued.StartNodeId);
        Assert.Equal("start", story.StartNodeId);
        Assert.Same(story.Nodes, continued.Nodes);
    }

    /// <summary>
    /// Guard-конструктор Choice: пустая метка выбрасывает ArgumentException.
    /// </summary>
    [Fact]
    public void Choice_EmptyLabel_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            new Choice(label: "", targetNodeId: "exit", condition: null, sideEffects: []));

        Assert.Throws<ArgumentException>(() =>
            new Choice(label: "   ", targetNodeId: "exit", condition: null, sideEffects: []));
    }
}
