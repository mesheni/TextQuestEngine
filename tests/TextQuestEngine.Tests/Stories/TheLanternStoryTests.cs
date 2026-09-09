using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты демо-истории «Фонарь» (stories/TheLantern/story.story): загрузка из выходной
/// директории, валидность, размер, концовки, достижимость всех узлов, покрытие функций.
/// </summary>
public class TheLanternStoryTests
{
    private static readonly string StoryPath =
        Path.Combine(AppContext.BaseDirectory, "stories", "TheLantern", "story.story");

    private static StoryDocument LoadStory()
    {
        Assert.True(File.Exists(StoryPath), "story.story должен копироваться в вывод через <Content Link=...>");
        return new StoryLoader().Load(StoryPath);
    }

    [Fact]
    public void Story_LoadsFromOutputDirectory()
    {
        var story = LoadStory();

        Assert.Equal("Фонарь", story.Title);
        Assert.Equal("start", story.StartNodeId);
    }

    [Fact]
    public void Story_PassesValidation()
    {
        var story = LoadStory();
        var report = new StoryValidator().Validate(story);

        Assert.False(report.HasErrors);
    }

    [Fact]
    public void Story_NodeCountInRange()
    {
        var story = LoadStory();

        Assert.InRange(story.Nodes.Count, 12, 15);
    }

    [Fact]
    public void Story_HasAtLeastThreeEndings()
    {
        var story = LoadStory();

        var endings = story.Nodes.Keys
            .Where(id => id.StartsWith("ending_", StringComparison.Ordinal))
            .ToList();

        Assert.True(endings.Count >= 3, $"Ожидалось >= 3 концовок, найдено {endings.Count}: {string.Join(", ", endings)}");
        Assert.Contains("ending_escape", endings);
        Assert.Contains("ending_lost", endings);
        Assert.Contains("ending_devoured", endings);
    }

    /// <summary>
    /// BFS-достижимость из startNodeId по рёбрам Choice.TargetNodeId И SideEffect.Goto.TargetNodeId;
    /// условные рёбра считаются достижимыми независимо от условий.
    /// </summary>
    [Fact]
    public void Story_AllNodesReachableFromStart()
    {
        var story = LoadStory();

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        queue.Enqueue(story.StartNodeId);

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!visited.Add(id) || !story.Nodes.TryGetValue(id, out var node))
            {
                continue;
            }

            foreach (var choice in node.Choices)
            {
                if (!visited.Contains(choice.TargetNodeId))
                {
                    queue.Enqueue(choice.TargetNodeId);
                }

                foreach (var effect in choice.SideEffects)
                {
                    if (effect is Goto go && !visited.Contains(go.TargetNodeId))
                    {
                        queue.Enqueue(go.TargetNodeId);
                    }
                }
            }
        }

        var unreachable = story.Nodes.Keys.Where(id => !visited.Contains(id)).ToList();
        Assert.Empty(unreachable);
    }

    [Fact]
    public void Story_UsesHasItemAndFlagIsSetConditions()
    {
        var story = LoadStory();

        var conditions = story.Nodes.Values
            .SelectMany(node => node.Choices)
            .Select(choice => choice.Condition)
            .Where(condition => condition is not null)
            .ToList();

        Assert.Contains(conditions, condition => condition is HasItem);
        Assert.Contains(conditions, condition => condition is FlagIsSet);
    }

    /// <summary>
    /// QA failure: удаление target одного узла -> висячая ссылка -> HasErrors==true
    /// с упоминанием узла и выбора.
    /// </summary>
    [Fact]
    public void Story_WithDanglingTarget_ReportsErrorMentioningNodeAndChoice()
    {
        var story = LoadStory();

        var start = story.Nodes["start"];
        var brokenChoices = start.Choices
            .Select((choice, index) => index == 0 ? choice with { TargetNodeId = "missing_node" } : choice)
            .ToList();
        var brokenNodes = new Dictionary<string, Node>(story.Nodes, StringComparer.Ordinal)
        {
            ["start"] = start with { Choices = brokenChoices },
        };
        var brokenStory = story with { Nodes = brokenNodes };

        var report = new StoryValidator().Validate(brokenStory);

        Assert.True(report.HasErrors);
        Assert.Contains(
            report.Errors,
            error => error.Message.Contains("start", StringComparison.Ordinal)
                     && error.Message.Contains("Взять фонарь и зажечь", StringComparison.Ordinal));
    }
}
