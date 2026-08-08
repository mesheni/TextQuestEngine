using TextQuestEngine.Core;
using Xunit;

namespace TextQuestEngine.Tests.Core;

/// <summary>
/// Тесты иммутабельного GameState: функциональные мутаторы, структурный компаратор ValueComparer,
/// документированные no-op.
/// </summary>
public class GameStateTests
{
    /// <summary>
    /// Цепочка мутаторов обновляет состояние, исходный экземпляр остаётся нетронутым (иммутабельность).
    /// </summary>
    [Fact]
    public void GameState_MutatorChain_UpdatesStateAndPreservesOriginal()
    {
        var original = GameState.Initial("start");
        var next = original
            .MarkVisited("start")
            .Goto("cave")
            .SetFlag("lit", true)
            .AddItem("lantern");

        Assert.Equal("cave", next.CurrentNodeId);
        Assert.True(next.Flags["lit"]);
        Assert.Contains("lantern", next.Inventory);
        Assert.Contains("start", next.Visited);

        // Исходный экземпляр не изменился.
        Assert.Equal("start", original.CurrentNodeId);
        Assert.False(original.Flags.ContainsKey("lit"));
        Assert.DoesNotContain("lantern", original.Inventory);
        Assert.DoesNotContain("cave", original.Visited);
    }

    /// <summary>
    /// Два независимо сконструированных одинаковых состояния равны по ValueComparer.
    /// </summary>
    [Fact]
    public void GameState_ValueComparer_EqualForIndependentlyBuiltStates()
    {
        var a = GameState.Initial("start")
            .MarkVisited("start").Goto("cave")
            .SetFlag("lit", true).SetVar("torch", 3).AddItem("lantern");
        var b = GameState.Initial("start")
            .MarkVisited("start").Goto("cave")
            .SetFlag("lit", true).SetVar("torch", 3).AddItem("lantern");

        Assert.Equal(a, b, GameState.ValueComparer);
    }

    /// <summary>
    /// Состояния, отличающиеся значением одного флага, не равны по ValueComparer.
    /// </summary>
    [Fact]
    public void GameState_ValueComparer_NotEqualWhenFlagDiffers()
    {
        var a = GameState.Initial("start").Goto("cave").SetFlag("lit", true);
        var b = a.SetFlag("lit", false);

        Assert.NotEqual(a, b, GameState.ValueComparer);
    }

    /// <summary>
    /// ValueComparer сравнивает Visited как множества: состояния, отличающиеся только порядком
    /// посещения, равны. (Авто-равенство record'ов — референсное для списков — считает их разными.)
    /// </summary>
    [Fact]
    public void GameState_ValueComparer_IgnoresVisitedOrder()
    {
        var a = GameState.Initial("start").MarkVisited("a").MarkVisited("b").Goto("cave");
        var b = GameState.Initial("start").MarkVisited("b").MarkVisited("a").Goto("cave");

        Assert.Equal(a, b, GameState.ValueComparer);
        Assert.False(Equals(a, b));
    }

    /// <summary>
    /// MarkVisited не создаёт дублей id.
    /// </summary>
    [Fact]
    public void GameState_MarkVisited_DeduplicatesNodeIds()
    {
        var state = GameState.Initial("start")
            .MarkVisited("start")
            .MarkVisited("start")
            .MarkVisited("cave");

        Assert.Equal(new[] { "start", "cave" }, state.Visited);
    }

    /// <summary>
    /// RemoveItem отсутствующего предмета — документированный no-op: возвращается тот же экземпляр,
    /// состояние не изменилось.
    /// </summary>
    [Fact]
    public void GameState_RemoveItem_MissingItemIsDocumentedNoOp()
    {
        var state = GameState.Initial("start").Goto("cave").AddItem("lantern");
        var unchanged = state.RemoveItem("sword");

        Assert.Same(state, unchanged);
        Assert.Contains("lantern", unchanged.Inventory);
    }

    /// <summary>
    /// RemoveItem удаляет существующий предмет, исходный экземпляр не меняется.
    /// </summary>
    [Fact]
    public void GameState_RemoveItem_RemovesExistingItem()
    {
        var state = GameState.Initial("start").Goto("cave").AddItem("lantern").AddItem("key");
        var updated = state.RemoveItem("lantern");

        Assert.DoesNotContain("lantern", updated.Inventory);
        Assert.Contains("key", updated.Inventory);
        Assert.Contains("lantern", state.Inventory);
    }

    /// <summary>
    /// IncVar отсчитывает от нуля для отсутствующей переменной и накапливает дельту.
    /// </summary>
    [Fact]
    public void GameState_IncVar_StartsFromZeroAndAccumulates()
    {
        var state = GameState.Initial("start").IncVar("torch", 2).IncVar("torch", -1);

        Assert.Equal(1, state.Vars["torch"]);
    }

    /// <summary>
    /// With выполняет массовое обновление, не трогая исходный экземпляр.
    /// </summary>
    [Fact]
    public void GameState_With_BulkUpdatesWithoutTouchingOriginal()
    {
        var state = GameState.Initial("start");
        var updated = state.With(
            currentNodeId: "cave",
            flags: new Dictionary<string, bool> { ["lit"] = true });

        Assert.Equal("cave", updated.CurrentNodeId);
        Assert.True(updated.Flags["lit"]);
        Assert.Equal("start", state.CurrentNodeId);
        Assert.False(state.Flags.ContainsKey("lit"));
    }
}
