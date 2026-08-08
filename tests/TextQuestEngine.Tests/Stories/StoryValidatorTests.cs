using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты StoryValidator: висячие таргеты, тупики, best-effort проверка условий.
/// </summary>
public class StoryValidatorTests
{
    private readonly StoryValidator _validator = new();

    private static StoryDocument Story(params (string Id, Node Node)[] nodes)
        => new(
            Guid.NewGuid(),
            "Test",
            "test",
            nodes[0].Id,
            nodes.ToDictionary(pair => pair.Id, pair => pair.Node, StringComparer.Ordinal));

    /// <summary>
    /// Выбор с висячим таргетом даёт одну ошибку с упоминанием id узла и метки выбора.
    /// </summary>
    [Fact]
    public void Validate_DanglingChoiceTarget_ReportsSingleErrorMentioningNodeAndChoice()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body", [new Choice("Открыть дверь", "missing", null, [])])));

        var report = _validator.Validate(story);

        var error = Assert.Single(report.Errors);
        Assert.Equal(ValidationErrorLevel.Error, error.Level);
        Assert.Contains("n1", error.Message, StringComparison.Ordinal);
        Assert.Contains("Открыть дверь", error.Message, StringComparison.Ordinal);
        Assert.True(report.HasErrors);
    }

    /// <summary>
    /// Сайд-эффект Goto с висячим таргетом даёт ошибку.
    /// </summary>
    [Fact]
    public void Validate_DanglingGotoTarget_ReportsError()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body",
                [new Choice("Идти в зал", "n2", null, [new Goto("missing"), new SetFlag("ending", true)])])),
            ("n2", new Node("n2", "End", "Body", [])));

        var report = _validator.Validate(story);

        var error = Assert.Single(report.Errors);
        Assert.Equal(ValidationErrorLevel.Error, error.Level);
        Assert.Contains("missing", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Идеально валидная 3-узловая история: ноль ошибок и ноль предупреждений
    /// (концовка помечена флагом, условие ссылается на устанавливаемый флаг).
    /// </summary>
    [Fact]
    public void Validate_CleanThreeNodeStory_NoErrorsNoWarnings()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body",
                [new Choice("Идти дальше", "n2", null, [new SetFlag("lit", true)])])),
            ("n2", new Node("n2", "Middle", "Body",
                [new Choice("Выйти", "n3", new FlagIsSet("lit"), [new SetFlag("ending", true)])])),
            ("n3", new Node("n3", "End", "Body", [])));

        var report = _validator.Validate(story);

        Assert.False(report.HasErrors);
        Assert.Empty(report.Warnings);
    }

    /// <summary>
    /// Терминальный узел (ноль выборов) без пометки окончания — одно предупреждение MissingEndingFlag.
    /// </summary>
    [Fact]
    public void Validate_TerminalNodeWithoutEndingFlag_ReportsSingleWarning()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body", [new Choice("Идти", "n2", null, [])])),
            ("n2", new Node("n2", "End", "Body", [])));

        var report = _validator.Validate(story);

        Assert.False(report.HasErrors);
        var warning = Assert.Single(report.Warnings);
        Assert.Equal(WarningLevel.MissingEndingFlag, warning.Warning);
        Assert.Contains("n2", warning.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// QA failure: самоссылающийся тупик (выбор ведёт в тот же узел) — только предупреждение, ноль ошибок.
    /// </summary>
    [Fact]
    public void Validate_SelfReferencingDeadEnd_ReportsOnlyWarning()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body", [new Choice("Ждать", "n1", null, [])])));

        var report = _validator.Validate(story);

        Assert.False(report.HasErrors);
        var warning = Assert.Single(report.Warnings);
        Assert.Equal(WarningLevel.MissingEndingFlag, warning.Warning);
    }

    /// <summary>
    /// Условие, ссылающееся на флаг, который нигде не устанавливается, — best-effort предупреждение.
    /// </summary>
    [Fact]
    public void Validate_ConditionReferencingUnknownFlag_ReportsBestEffortWarning()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body",
                [new Choice("Осмотреться", "n1", new FlagIsSet("lit"), [])])));

        var report = _validator.Validate(story);

        Assert.False(report.HasErrors);
        Assert.Contains(
            report.Warnings,
            warning => warning.Warning == WarningLevel.UnknownConditionReference
                       && warning.Message.Contains("lit", StringComparison.Ordinal));
    }
}
