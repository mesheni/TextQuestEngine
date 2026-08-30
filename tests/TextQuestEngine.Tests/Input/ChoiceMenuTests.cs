using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Input;

/// <summary>
/// Тесты ConsoleInput: menu-first выбор, легенда хoткеев, подтверждение выхода.
/// </summary>
public class ChoiceMenuTests
{
    private static readonly Choice Choice1 = new("Светлая тропа", "n2", null, []);
    private static readonly Choice Choice2 = new("Ждать", "n1", null, []);
    private static readonly Choice Choice3 = new("Кричать", "n3", null, []);
    private static readonly IReadOnlyList<Choice> Available = [Choice1, Choice2, Choice3];

    private static (ConsoleInput Input, TestConsole Console) CreateInput()
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        return (new ConsoleInput(console, new RendererOptions(TypewriterMsPerChar: 0)), console);
    }

    /// <summary>
    /// DownArrow один раз (индекс 1 из 3) + Enter: возвращается Choose(1);
    /// отфильтрованный Engine выбор отсутствует в выведенном промпте;
    /// легенда хoткеев присутствует до меню.
    /// </summary>
    [Fact]
    public void ReadCommand_DownArrowOnce_ReturnsChooseOneAndHidesFilteredChoice()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);

        var command = input.ReadCommand(Available, GameState.Initial("n1"));

        var choose = Assert.IsType<Choose>(command);
        Assert.Equal(1, choose.Index);

        // Легенда plain-режима (правдивая: SelectionPrompt без привязок клавиш) — до меню.
        Assert.True(
            console.Output.IndexOf("Esc — выход", StringComparison.Ordinal)
            < console.Output.IndexOf("Ваш выбор:", StringComparison.Ordinal),
            "Легенда управления должна выводиться до меню.");

        // Меню показывает только выжившие выборы; отфильтрованного нет.
        Assert.Contains("Светлая тропа", console.Output, StringComparison.Ordinal);
        Assert.Contains("Ждать", console.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Скрытый путь", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Quit (Escape в меню) триггерит confirmation-промпт; ответ "n" — возврат в цикл (IgnoredCommand).
    /// (ConfirmationPrompt в 0.57.2 читает текст+Enter, не одиночную клавишу.)
    /// </summary>
    [Fact]
    public void ReadCommand_EscapeThenNo_ReturnsIgnoredCommandAndShowsConfirmation()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.Escape);
        console.Input.PushText("n");
        console.Input.PushKey(ConsoleKey.Enter);

        var command = input.ReadCommand(Available, GameState.Initial("n1"));

        Assert.IsType<IgnoredCommand>(command);
        Assert.Contains("Выйти без сохранения?", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Quit (Escape) + подтверждение "y": возвращается Quit.
    /// </summary>
    [Fact]
    public void ReadCommand_EscapeThenYes_ReturnsQuit()
    {
        var (input, console) = CreateInput();
        console.Input.PushKey(ConsoleKey.Escape);
        console.Input.PushText("y");
        console.Input.PushKey(ConsoleKey.Enter);

        var command = input.ReadCommand(Available, GameState.Initial("n1"));

        Assert.IsType<Quit>(command);
        Assert.Contains("Выйти без сохранения?", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// QA failure: пустой surviving-список — InvalidOperationException("No choices available")
    /// (Engine обязан short-circuit к Finished; здесь — assert контракта).
    /// </summary>
    [Fact]
    public void ReadCommand_EmptyAvailable_ThrowsInvalidOperationException()
    {
        var (input, _) = CreateInput();

        var exception = Assert.Throws<InvalidOperationException>(
            () => input.ReadCommand([], GameState.Initial("n1")));

        Assert.Contains("No choices available", exception.Message, StringComparison.Ordinal);
    }
}
