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
    /// Сайд-эффект Goto с висячим таргетом даёт ошибку. Пометка ending атрибутируется
    /// узлу приземления (несуществующему «missing»), поэтому реальный target n2 получает
    /// ожидаемое предупреждение MissingEndingFlag — assert только на уровне Error.
    /// </summary>
    [Fact]
    public void Validate_DanglingGotoTarget_ReportsError()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body",
                [new Choice("Идти в зал", "n2", null, [new Goto("missing"), new SetFlag("ending", true)])])),
            ("n2", new Node("n2", "End", "Body", [])));

        var report = _validator.Validate(story);

        var error = Assert.Single(report.Errors, e => e.Level == ValidationErrorLevel.Error);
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

    /// <summary>
    /// Составное условие проверяется рекурсивно до листьев: неизвестный предмет внутри
    /// Any/Not внутри All даёт предупреждение, известные листья — нет.
    /// </summary>
    [Fact]
    public void Validate_CompositeCondition_ChecksLeavesRecursively()
    {
        var condition = new All(
        [
            new HasItem("key"),
            new Any([new FlagIsSet("lit"), new Not(new HasItem("ghost_orb"))]),
        ]);
        var story = Story(
            ("n1", new Node("n1", "Start", "Body",
                [new Choice("Открыть дверь", "n2", condition,
                    [new AddItem("key"), new SetFlag("lit", true), new SetFlag("ending", true)])])),
            ("n2", new Node("n2", "End", "Body", [])));

        var report = _validator.Validate(story);

        Assert.False(report.HasErrors);
        var warning = Assert.Single(report.Warnings);
        Assert.Equal(WarningLevel.UnknownConditionReference, warning.Warning);
        Assert.Contains("ghost_orb", warning.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// QA: отсутствующий стартовый узел — ошибка (раньше проходил валидацию молча
    /// и падал только в рантайме движка).
    /// </summary>
    [Fact]
    public void Validate_MissingStartNode_ReportsError()
    {
        var story = new StoryDocument(
            Guid.NewGuid(),
            "Test",
            "test",
            "missing",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["n1"] = new Node("n1", "Start", "Body", []),
            });

        var report = _validator.Validate(story);

        Assert.True(report.HasErrors);
        Assert.Contains(
            report.Errors,
            error => error.Level == ValidationErrorLevel.Error
                     && error.Message.Contains("missing", StringComparison.Ordinal)
                     && error.Message.Contains("стартовый", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Дублирующиеся label в одном узле — предупреждение DuplicateChoiceLabel.
    /// </summary>
    [Fact]
    public void Validate_DuplicateChoiceLabels_ReportsWarning()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body",
            [
                new Choice("Ждать", "n2", null, []),
                new Choice("Ждать", "n1", null, []),
            ])),
            ("n2", new Node("n2", "End", "Body", [])));

        var report = _validator.Validate(story);

        Assert.False(report.HasErrors);
        Assert.Contains(
            report.Warnings,
            warning => warning.Warning == WarningLevel.DuplicateChoiceLabel
                       && warning.Message.Contains("Ждать", StringComparison.Ordinal));
    }

    /// <summary>
    /// Пометка ending атрибутируется узлу ПРИЗЕМЛЕНИЯ с учётом Goto-редиректа:
    /// концовка — goto-узел n3, а не формальная цель выбора n2 (симметрично Engine.ApplyChoice).
    /// Раньше n2 получал пометку, а реальная концовка n3 — ложное предупреждение.
    /// </summary>
    [Fact]
    public void Validate_EndingFlagWithGoto_AttributesLandedNode()
    {
        var story = Story(
            ("n1", new Node("n1", "Start", "Body",
                [new Choice("Бежать", "n2", null, [new Goto("n3"), new SetFlag("ending", true)])])),
            ("n2", new Node("n2", "Decoy", "Body", [new Choice("Назад", "n1", null, [])])),
            ("n3", new Node("n3", "End", "Body", [])));

        var report = _validator.Validate(story);

        Assert.False(report.HasErrors);
        Assert.Empty(report.Warnings);
    }
}
