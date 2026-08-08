using System.Text;
using Spectre.Console;
using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Input;

/// <summary>
/// Ввод игрока через консоль Spectre: menu-first (SelectionPrompt) по допущению A4.
/// Легенда хoткеев выводится перед меню; выход — Escape (CancelResult меню) с подтверждением
/// через ConfirmationPrompt (инстансный, нетестируемый через TestConsole статический
/// <c>AnsiConsole.Confirm</c> не используется).
/// </summary>
public sealed class ConsoleInput : IInput
{
    private readonly IAnsiConsole _console;
    private readonly RendererOptions _options;

    /// <summary>Создаёт консольный ввод.</summary>
    /// <param name="console">Консоль (в тестах — <c>TestConsole</c>).</param>
    /// <param name="options">Настройки рендеринга.</param>
    public ConsoleInput(IAnsiConsole console, RendererOptions options)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc/>
    public Command ReadCommand(IReadOnlyList<Choice> available, GameState state)
    {
        ArgumentNullException.ThrowIfNull(available);

        // Контракт: Engine должен был short-circuit к Finished до вызова при пустом списке.
        if (available.Count == 0)
        {
            throw new InvalidOperationException("No choices available");
        }

        PrintHotkeyLegend();

        var prompt = new SelectionPrompt<Choice>()
            .Title("Ваш выбор:")
            .PageSize(10)
            .UseConverter(choice => choice.Label);
        prompt.AddChoices(available);
        // Escape отменяет меню -> подтверждение выхода. Null — сентинел отмены
        // (null! допустим: сигнатура Func<Choice> не-null, контракт проверяется через `is null` ниже).
        prompt.CancelResult = () => null!;

        var selected = _console.Prompt(prompt);
        if (selected is null)
        {
            var quit = _console.Prompt(new ConfirmationPrompt("Выйти без сохранения?"));
            return quit ? new Quit() : new IgnoredCommand();
        }

        // Индекс — позиция в ИСХОДНОМ surviving-списке (не в переупорядоченном выводе).
        var index = available.ToList().IndexOf(selected);
        return new Choose(index);
    }

    /// <inheritdoc/>
    public string? ReadText(string prompt)
    {
        return _console.Prompt(new TextPrompt<string>(prompt));
    }

    private void PrintHotkeyLegend()
    {
        var builder = new StringBuilder();
        foreach (var (key, action) in HotkeyMap.Legend)
        {
            if (builder.Length > 0)
            {
                builder.Append("  ");
            }

            builder.Append($"[bold]{KeyToText(key)}[/] {action}");
        }

        _console.Write(new Markup(builder.ToString()));
    }

    private static string KeyToText(ConsoleKey key)
        => key switch
        {
            ConsoleKey.Oem2 => "?",
            _ => key.ToString(),
        };
}
