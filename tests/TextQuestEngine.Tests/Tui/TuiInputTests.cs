using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Tui;
using Xunit;

namespace TextQuestEngine.Tests.Tui;

/// <summary>
/// Тесты TuiInput: собственный цикл клавиш (без SelectionPrompt — тот несовместим с Live).
/// Клавиши пушатся в TestConsole.Input; хоткеи S/L/I/H/F реально привязаны.
/// </summary>
public class TuiInputTests
{
    private static readonly Choice Choice1 = new("Светлая тропа", "n2", null, []);
    private static readonly Choice Choice2 = new("Ждать", "n1", null, []);
    private static readonly IReadOnlyList<Choice> Available = [Choice1, Choice2];

    private static (TuiInput Input, TestConsole Console) CreateInput(IReadOnlyList<string>? slots = null)
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        var options = new RendererOptions(TypewriterMsPerChar: 0);
        var shell = new TuiShell(console, options);
        var renderer = new TuiRenderer(shell, console);
        var parser = new CommandParser(renderer);
        var input = new TuiInput(console, shell, parser, slots is null ? null : () => slots);
        return (input, console);
    }

    [Fact]
    public void ReadCommand_Enter_ReturnsChooseZero()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.Enter);

        var choose = Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Equal(0, choose.Index);
    }

    [Fact]
    public void ReadCommand_DownArrowEnter_ReturnsChooseOne()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        var choose = Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Equal(1, choose.Index);
    }

    [Fact]
    public void ReadCommand_UpArrowFromFirst_WrapsToLastChoice()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.UpArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        var choose = Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Equal(1, choose.Index);
    }

    /// <summary>
    /// Regression: одинаково подписанные выборы. SelectionPrompt + IndexOf (plain-режим)
    /// возвращал ПЕРВЫЙ индекс всегда; TuiInput трекает индекс напрямую.
    /// </summary>
    [Fact]
    public void ReadCommand_DuplicateLabels_DownArrowEnterSelectsSecondIndex()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        var duplicated = new Choice[]
        {
            new("Ждать", "n2", null, []),
            new("Ждать", "n3", null, []),
        };

        var choose = Assert.IsType<Choose>(input.ReadCommand(duplicated, GameState.Initial("n1")));

        Assert.Equal(1, choose.Index);
    }

    [Fact]
    public void ReadCommand_QThenYes_ReturnsQuit()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.Q);
        console.Input.PushKey(ConsoleKey.Y);

        Assert.IsType<Quit>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_QThenNo_ReturnsToMenu()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.Q);
        console.Input.PushKey(ConsoleKey.N);
        console.Input.PushKey(ConsoleKey.Enter);

        var choose = Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Equal(0, choose.Index);
    }

    [Fact]
    public void ReadCommand_EscapeThenYes_ReturnsQuit()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.Escape);
        console.Input.PushKey(ConsoleKey.Y);

        Assert.IsType<Quit>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_CtrlC_ReturnsQuit()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(new ConsoleKeyInfo('c', ConsoleKey.C, shift: false, alt: false, control: true));

        Assert.IsType<Quit>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_SaveWithEmptyName_ReturnsAutosaveSave()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.S);
        console.Input.PushKey(ConsoleKey.Enter);

        var save = Assert.IsType<Save>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Null(save.SlotName);
    }

    [Fact]
    public void ReadCommand_SaveWithTypedName_CarriesSlotName()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.S);
        console.Input.PushText("slot1");
        console.Input.PushKey(ConsoleKey.Enter);

        var save = Assert.IsType<Save>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Equal("slot1", save.SlotName);
    }

    [Fact]
    public void ReadCommand_SaveEscape_CancelsBackToMenu()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.S);
        console.Input.PushKey(ConsoleKey.Escape);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_LoadWithSlots_DownArrowEnter_ReturnsSecondSlot()
    {
        var (input, console) = CreateInput(slots: ["autosave", "manual"]);
        console.Input.PushKey(ConsoleKey.L);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        var load = Assert.IsType<Load>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Equal("manual", load.SlotName);
    }

    [Fact]
    public void ReadCommand_LoadWithNoSlots_ReturnsToMenu()
    {
        var (input, console) = CreateInput(slots: []);
        console.Input.PushKey(ConsoleKey.L);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_LoadEscape_CancelsBackToMenu()
    {
        var (input, console) = CreateInput(slots: ["autosave"]);
        console.Input.PushKey(ConsoleKey.L);
        console.Input.PushKey(ConsoleKey.Escape);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_I_ReturnsInventory()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.I);

        Assert.IsType<Inventory>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Theory]
    [InlineData(ConsoleKey.H)]
    [InlineData(ConsoleKey.Oem2)]
    public void ReadCommand_HelpHotkeys_ReturnHelp(ConsoleKey helpKey)
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(helpKey);

        Assert.IsType<Help>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_FThenLookVerb_ReturnsLook()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.F);
        console.Input.PushText("look");
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.IsType<Look>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_FThenSaveVerb_CarriesSlotName()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.F);
        console.Input.PushText("save slot1");
        console.Input.PushKey(ConsoleKey.Enter);

        var save = Assert.IsType<Save>(input.ReadCommand(Available, GameState.Initial("n1")));

        Assert.Equal("slot1", save.SlotName);
    }

    /// <summary>
    /// Голый «load» в free-text: подсказка + IgnoredCommand — игрок ОСТАЁТСЯ в режиме ввода
    /// (не возвращается в меню и не видит дубль «Неизвестная команда»).
    /// </summary>
    [Fact]
    public void ReadCommand_FThenBareLoad_StaysInTextModeUntilEscape()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.F);
        console.Input.PushText("load");
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.Escape);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_FThenEscape_CancelsBackToMenu()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.F);
        console.Input.PushKey(ConsoleKey.Escape);
        console.Input.PushKey(ConsoleKey.Enter);

        Assert.IsType<Choose>(input.ReadCommand(Available, GameState.Initial("n1")));
    }

    [Fact]
    public void ReadCommand_EmptyAvailable_ThrowsInvalidOperationException()
    {
        var (input, _) = CreateInput();

        var exception = Assert.Throws<InvalidOperationException>(
            () => input.ReadCommand([], GameState.Initial("n1")));

        Assert.Contains("No choices available", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadText_ReturnsTypedTextAndNullOnEscape()
    {
        var (input, console) = CreateInput();
        // TestConsole не умеет пушить не-ASCII (ConsoleKey ограничен 0-255); ASCII достаточно.
        console.Input.PushText("hello");
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.Escape);

        Assert.Equal("hello", input.ReadText(">"));
        Assert.Null(input.ReadText(">"));
    }
}
