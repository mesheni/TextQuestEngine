using TextQuestEngine.Core;
using TextQuestEngine.Stories.Evaluator;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты ConditionEvaluator и SideEffectApplier: каждый подтип union'ов, контракты отсутствующих
/// флагов/переменных, иммутабельность входного состояния.
/// </summary>
public class EvaluatorTests
{
    private readonly IConditionEvaluator _conditions = new ConditionEvaluator();
    private readonly ISideEffectApplier _effects = new SideEffectApplier();

    // --- Условия ---

    [Fact]
    public void Condition_FlagIsSet_TrueWhenSet_FalseWhenUnsetOrMissing()
    {
        var setState = GameState.Initial("start").SetFlag("lit", true);
        var unsetState = GameState.Initial("start").SetFlag("lit", false);
        var missingState = GameState.Initial("start");

        Assert.True(_conditions.Evaluate(new FlagIsSet("lit"), setState));
        Assert.False(_conditions.Evaluate(new FlagIsSet("lit"), unsetState));
        // Контракт: отсутствующий ключ -> false, без исключения.
        Assert.False(_conditions.Evaluate(new FlagIsSet("lit"), missingState));
    }

    [Fact]
    public void Condition_VarEq_TrueWhenEqual_FalseWhenDifferent()
    {
        var state = GameState.Initial("start").SetVar("score", 7);

        Assert.True(_conditions.Evaluate(new VarEq("score", 7), state));
        Assert.False(_conditions.Evaluate(new VarEq("score", 8), state));
    }

    [Fact]
    public void Condition_VarEq_MissingVariable_ThrowsKeyNotFoundException()
    {
        var state = GameState.Initial("start");

        Assert.Throws<KeyNotFoundException>(() => _conditions.Evaluate(new VarEq("score", 1), state));
    }

    [Fact]
    public void Condition_VarGt_TrueWhenGreater_FalseOtherwise()
    {
        var state = GameState.Initial("start").SetVar("hp", 5);

        Assert.True(_conditions.Evaluate(new VarGt("hp", 3), state));
        Assert.False(_conditions.Evaluate(new VarGt("hp", 5), state));
        Assert.False(_conditions.Evaluate(new VarGt("hp", 7), state));
    }

    [Fact]
    public void Condition_VarLt_TrueWhenLess_FalseOtherwise()
    {
        var state = GameState.Initial("start").SetVar("hp", 5);

        Assert.True(_conditions.Evaluate(new VarLt("hp", 7), state));
        Assert.False(_conditions.Evaluate(new VarLt("hp", 5), state));
        Assert.False(_conditions.Evaluate(new VarLt("hp", 3), state));
    }

    [Fact]
    public void Condition_VarGtOrVarLt_MissingVariable_ThrowsKeyNotFoundException()
    {
        var state = GameState.Initial("start");

        Assert.Throws<KeyNotFoundException>(() => _conditions.Evaluate(new VarGt("hp", 1), state));
        Assert.Throws<KeyNotFoundException>(() => _conditions.Evaluate(new VarLt("hp", 1), state));
    }

    [Fact]
    public void Condition_HasItem_TrueWhenInInventory_FalseWhenMissing()
    {
        var state = GameState.Initial("start").AddItem("lantern");

        Assert.True(_conditions.Evaluate(new HasItem("lantern"), state));
        Assert.False(_conditions.Evaluate(new HasItem("sword"), state));
    }

    [Fact]
    public void Condition_All_TrueOnlyWhenAllChildrenTrue_EmptyIsTrue()
    {
        var state = GameState.Initial("start").SetFlag("lit", true).SetVar("fear", 1);

        Assert.True(_conditions.Evaluate(new All([]), state));
        Assert.True(_conditions.Evaluate(
            new All([new FlagIsSet("lit"), new VarLt("fear", 3)]), state));
        Assert.False(_conditions.Evaluate(
            new All([new FlagIsSet("lit"), new HasItem("key")]), state));
    }

    [Fact]
    public void Condition_Any_TrueWhenAnyChildTrue_EmptyIsFalse()
    {
        var state = GameState.Initial("start").AddItem("key");

        Assert.False(_conditions.Evaluate(new Any([]), state));
        Assert.True(_conditions.Evaluate(
            new Any([new FlagIsSet("lit"), new HasItem("key")]), state));
        Assert.False(_conditions.Evaluate(
            new Any([new FlagIsSet("lit"), new HasItem("sword")]), state));
    }

    [Fact]
    public void Condition_Not_InvertsChildResult()
    {
        var state = GameState.Initial("start").AddItem("key");

        Assert.True(_conditions.Evaluate(new Not(new HasItem("sword")), state));
        Assert.False(_conditions.Evaluate(new Not(new HasItem("key")), state));
    }

    [Fact]
    public void Condition_Composite_NestedArbitraryDepth()
    {
        // not (has sword) and (has key or fear > 2)
        var condition = new All(
        [
            new Not(new HasItem("sword")),
            new Any([new HasItem("key"), new VarGt("fear", 2)]),
        ]);

        var matching = GameState.Initial("start").AddItem("key").SetVar("fear", 0);
        var viaFear = GameState.Initial("start").SetVar("fear", 3);
        var failing = GameState.Initial("start").SetVar("fear", 1);

        Assert.True(_conditions.Evaluate(condition, matching));
        Assert.True(_conditions.Evaluate(condition, viaFear));
        Assert.False(_conditions.Evaluate(condition, failing));
    }

    [Fact]
    public void Condition_Composite_MissingVarInChildren_StrictContract()
    {
        // Строгий контракт распространяется на вложенные Var-условия.
        var condition = new Any([new FlagIsSet("lit"), new VarLt("fear", 3)]);
        var state = GameState.Initial("start");

        Assert.Throws<KeyNotFoundException>(() => _conditions.Evaluate(condition, state));
    }

    // --- Сайд-эффекты ---

    [Fact]
    public void Effects_SetFlag_AppliesAndPreservesInput()
    {
        var input = GameState.Initial("start");
        var result = _effects.Apply(new SetFlag("lit", true), input);

        Assert.True(result.Flags["lit"]);
        Assert.False(input.Flags.ContainsKey("lit"));
    }

    [Fact]
    public void Effects_ClearFlag_RemovesKeyAndPreservesOthers()
    {
        var input = GameState.Initial("start").SetFlag("lit", true).SetFlag("door", true);
        var result = _effects.Apply(new ClearFlag("lit"), input);

        Assert.False(result.Flags.ContainsKey("lit"));
        Assert.True(result.Flags["door"]);
        Assert.True(input.Flags.ContainsKey("lit"));
    }

    [Fact]
    public void Effects_SetVar_AppliesAndPreservesInput()
    {
        var input = GameState.Initial("start");
        var result = _effects.Apply(new SetVar("score", 10), input);

        Assert.Equal(10, result.Vars["score"]);
        Assert.False(input.Vars.ContainsKey("score"));
    }

    [Fact]
    public void Effects_IncVar_IncrementsExistingVariableAndPreservesInput()
    {
        var input = GameState.Initial("start").SetVar("score", 3);
        var result = _effects.Apply(new IncVar("score", 2), input);

        Assert.Equal(5, result.Vars["score"]);
        Assert.Equal(3, input.Vars["score"]);
    }

    [Fact]
    public void Effects_IncVar_MissingVariable_ThrowsKeyNotFoundException()
    {
        var state = GameState.Initial("start");

        // QA failure-сценарий: IncVar("score",1) на состоянии без score бросает KeyNotFoundException.
        Assert.Throws<KeyNotFoundException>(() => _effects.Apply(new IncVar("score", 1), state));
    }

    [Fact]
    public void Effects_AddItem_AddsWithoutDuplicates()
    {
        var input = GameState.Initial("start");
        var once = _effects.Apply(new AddItem("lantern"), input);
        var twice = _effects.Apply(new AddItem("lantern"), once);

        Assert.Contains("lantern", once.Inventory);
        Assert.Single(twice.Inventory);
        Assert.DoesNotContain("lantern", input.Inventory);
    }

    [Fact]
    public void Effects_RemoveItem_RemovesExistingItem()
    {
        var input = GameState.Initial("start").AddItem("lantern").AddItem("key");
        var result = _effects.Apply(new RemoveItem("lantern"), input);

        Assert.DoesNotContain("lantern", result.Inventory);
        Assert.Contains("key", result.Inventory);
        Assert.Contains("lantern", input.Inventory);
    }

    [Fact]
    public void Effects_RemoveItem_MissingItem_IsNoOp()
    {
        var input = GameState.Initial("start").AddItem("lantern");
        var result = _effects.Apply(new RemoveItem("sword"), input);

        Assert.Equal(input, result, GameState.ValueComparer);
        Assert.Contains("lantern", result.Inventory);
    }

    [Fact]
    public void Effects_Goto_ChangesCurrentNodeIdAndPreservesInput()
    {
        var input = GameState.Initial("start").MarkVisited("start");
        var result = _effects.Apply(new Goto("cave"), input);

        Assert.Equal("cave", result.CurrentNodeId);
        Assert.Equal("start", input.CurrentNodeId);
    }

    [Fact]
    public void Effects_ChainOfEffects_AppliesAllWithoutMutatingInput()
    {
        var input = GameState.Initial("start").MarkVisited("start");
        var result = input;
        foreach (var effect in (SideEffect[])
        [
            new SetFlag("lit", true),
            new SetVar("score", 1),
            new AddItem("lantern"),
            new Goto("cave"),
        ])
        {
            result = _effects.Apply(effect, result);
        }

        Assert.Equal("cave", result.CurrentNodeId);
        Assert.True(result.Flags["lit"]);
        Assert.Equal(1, result.Vars["score"]);
        Assert.Contains("lantern", result.Inventory);

        // Входное состояние не изменилось ни одним из применённых эффектов.
        Assert.Equal("start", input.CurrentNodeId);
        Assert.Empty(input.Flags);
        Assert.Empty(input.Vars);
        Assert.Empty(input.Inventory);
    }
}
