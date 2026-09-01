using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Input;

/// <summary>
/// Тесты PrefacedInput: поставленные команды выдаются раньше базового ввода,
/// ReadText делегируется без изменений.
/// </summary>
public class PrefacedInputTests
{
    private static readonly IReadOnlyList<Choice> Available =
        [new Choice("Дальше", "n2", null, [])];

    private sealed class StubInput : IInput
    {
        public Command ReadCommand(IReadOnlyList<Choice> available, GameState state)
            => new Choose(0);

        public string? ReadText(string prompt) => "stub-text";
    }

    [Fact]
    public void ReadCommand_QueuedCommandsComeFirstInOrder()
    {
        IInput input = new PrefacedInput(new StubInput(), new Load("slot1"), new Inventory());

        var first = input.ReadCommand(Available, GameState.Initial("n1"));
        var second = input.ReadCommand(Available, GameState.Initial("n1"));
        var third = input.ReadCommand(Available, GameState.Initial("n1"));

        var load = Assert.IsType<Load>(first);
        Assert.Equal("slot1", load.SlotName);
        Assert.IsType<Inventory>(second);
        Assert.IsType<Choose>(third);
    }

    [Fact]
    public void ReadCommand_WithoutQueuedCommands_DelegatesImmediately()
    {
        IInput input = new PrefacedInput(new StubInput());

        var command = input.ReadCommand(Available, GameState.Initial("n1"));

        Assert.IsType<Choose>(command);
    }

    [Fact]
    public void ReadText_DelegatesToInnerInput()
    {
        IInput input = new PrefacedInput(new StubInput(), new Load("slot1"));

        Assert.Equal("stub-text", input.ReadText("ввод"));
    }

    [Fact]
    public void Ctor_NullInner_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new PrefacedInput(null!));
    }
}
