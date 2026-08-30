using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;
using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Tui;

/// <summary>
/// Ввод TUI: собственный цикл клавиш над <c>IAnsiConsole.Input</c> — промпты Spectre
/// (SelectionPrompt/TextPrompt) несовместимы с активным Live-регионом шелла. Хоткеи
/// РЕАЛЬНО привязаны: стрелки/Enter — выбор, S — сохранить, L — загрузить, I — инвентарь,
/// H/? — помощь, F — свободный ввод команд (глагольный парсер), Q/Esc — выход с подтверждением,
/// Ctrl+C — тихий выход (TreatControlCAsInput). Подтверждения и ввод текста — inline в футере.
/// </summary>
public sealed class TuiInput : IInput
{
    private const int MaxVisibleChoices = 10;

    private readonly IAnsiConsole _console;
    private readonly TuiShell _shell;
    private readonly CommandParser _parser;
    private readonly Func<IReadOnlyList<string>>? _slotsProvider;

    /// <summary>Создаёт TUI-ввод.</summary>
    /// <param name="console">Консоль (в тестах — <c>TestConsole</c> с запушенными клавишами).</param>
    /// <param name="shell">TUI-шелл (футер/сообщения).</param>
    /// <param name="parser">Глагольный парсер free-text режима (клавиша F).</param>
    /// <param name="slotsProvider">Доступ к списку слотов сохранений для диалога загрузки (L).</param>
    public TuiInput(
        IAnsiConsole console,
        TuiShell shell,
        CommandParser parser,
        Func<IReadOnlyList<string>>? slotsProvider = null)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _slotsProvider = slotsProvider;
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

        // Ctrl+C читается как обычная клавиша: выход идёт через Quit (единая точка),
        // а не мгновенное убийство процесса посреди рендера. В headless-средах
        // (тест-раннеры, редирект) дескриптор консоли недоступен — тихо пропускаем.
        var previousTreatControlCAsInput = TryGetTreatControlCAsInput();
        TrySetTreatControlCAsInput(true);
        try
        {
            var selected = 0;
            while (true)
            {
                _shell.SetState(state);
                _shell.SetFooter(BuildMenuFooter("Ваш выбор", available, selected));
                var key = ReadKey();
                if (IsControlC(key))
                {
                    return new Quit();
                }

                switch (key.Key)
                {
                    case ConsoleKey.UpArrow:
                        selected = (selected - 1 + available.Count) % available.Count;
                        break;

                    case ConsoleKey.DownArrow:
                        selected = (selected + 1) % available.Count;
                        break;

                    case ConsoleKey.Enter:
                        // Индекс — позиция в ИСХОДНОМ списке: трекается напрямую,
                        // дубликаты выборов не схлопываются (в отличие от IndexOf).
                        return new Choose(selected);

                    case ConsoleKey.Q or ConsoleKey.Escape:
                        if (ConfirmQuit())
                        {
                            return new Quit();
                        }

                        break;

                    case ConsoleKey.S:
                        var save = ReadSaveSlot();
                        if (save is not null)
                        {
                            return save;
                        }

                        break;

                    case ConsoleKey.L:
                        var load = ReadLoadSlot();
                        if (load is not null)
                        {
                            return load;
                        }

                        break;

                    case ConsoleKey.I:
                        return new Inventory();

                    case ConsoleKey.H or ConsoleKey.Oem2:
                        return new Help();

                    case ConsoleKey.F:
                        var command = ReadCommandLine();
                        if (command is not null)
                        {
                            return command;
                        }

                        break;

                    // Остальные клавиши в menu-режиме игнорируются.
                }
            }
        }
        finally
        {
            TrySetTreatControlCAsInput(previousTreatControlCAsInput);
        }
    }

    /// <inheritdoc/>
    public string? ReadText(string prompt)
        => ReadTextEntry(prompt);

    // Spectre 0.57.2: IAnsiConsoleInput.ReadKey возвращает BCL ConsoleKeyInfo? (типа KeyPress ещё нет);
    // null от реальной консоли не приходит, default.Key == 0 игнорируется switch'ами ниже.
    private ConsoleKeyInfo ReadKey()
        => _console.Input.ReadKey(intercept: true) ?? default;

    private static bool TryGetTreatControlCAsInput()
    {
        try
        {
            return Console.TreatControlCAsInput;
        }
        catch (Exception ex) when (ex is IOException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static void TrySetTreatControlCAsInput(bool value)
    {
        try
        {
            Console.TreatControlCAsInput = value;
        }
        catch (Exception ex) when (ex is IOException or PlatformNotSupportedException)
        {
            // Headless (тест-раннер, редирект): дескриптор консоли недоступен.
        }
    }

    private static bool IsControlC(ConsoleKeyInfo key)
        => key.Key == ConsoleKey.C && (key.Modifiers & ConsoleModifiers.Control) != 0;

    /// <summary>Подтверждение выхода: y — выйти, n/Esc/Enter — остаться.</summary>
    private bool ConfirmQuit()
    {
        while (true)
        {
            _shell.SetFooter(BuildNoteFooter("Выйти без сохранения? [bold]y/n[/]"));
            var key = ReadKey();
            if (IsControlC(key) || key.Key == ConsoleKey.Y)
            {
                return true;
            }

            if (key.Key is ConsoleKey.N or ConsoleKey.Escape or ConsoleKey.Enter)
            {
                return false;
            }
        }
    }

    /// <summary>Диалог сохранения: имя слота (Enter — autosave, Esc — отмена).</summary>
    private Command? ReadSaveSlot()
    {
        var name = ReadTextEntry("Имя слота [grey](Enter — autosave, Esc — отмена)[/]:");
        if (name is null)
        {
            return null;
        }

        var trimmed = name.Trim();
        return new Save(trimmed.Length == 0 ? null : trimmed);
    }

    /// <summary>Диалог загрузки: список слотов из ISaveManager.ListSlots, Esc — отмена.</summary>
    private Command? ReadLoadSlot()
    {
        var slots = _slotsProvider?.Invoke() ?? [];
        if (slots.Count == 0)
        {
            _shell.AddMessage("Сохранений нет.");
            return null;
        }

        var selected = 0;
        while (true)
        {
            _shell.SetFooter(BuildListFooter("Загрузить слот", slots, selected));
            var key = ReadKey();
            if (IsControlC(key))
            {
                return new Quit();
            }

            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    selected = (selected - 1 + slots.Count) % slots.Count;
                    break;

                case ConsoleKey.DownArrow:
                    selected = (selected + 1) % slots.Count;
                    break;

                case ConsoleKey.Enter:
                    return new Load(slots[selected]);

                case ConsoleKey.Escape:
                    return null;
            }
        }
    }

    /// <summary>
    /// Free-text режим (F): inline-ввод строки в футере, Enter — парсинг глаголов.
    /// IgnoredCommand (пустой ввод, подсказки по формам) оставляет игрока в режиме ввода.
    /// </summary>
    private Command? ReadCommandLine()
    {
        while (true)
        {
            var text = ReadTextEntry("Команда [grey](Enter — выполнить, Esc — назад)[/]:");
            if (text is null)
            {
                return null;
            }

            // TuiRenderer завершается синхронно (AddMessage), поэтому блокирующее
            // ожидание здесь не захватывает поток и не дедлокается.
            var command = _parser.ParseAsync(text).GetAwaiter().GetResult();
            if (command is IgnoredCommand)
            {
                continue;
            }

            return command;
        }
    }

    /// <summary>Inline-ввод текста в футере: Esc — отмена (null), Ctrl+C — отмена.</summary>
    private string? ReadTextEntry(string promptMarkup)
    {
        var buffer = new StringBuilder();
        while (true)
        {
            _shell.SetFooter(BuildTextEntryFooter(promptMarkup, buffer.ToString()));
            var key = ReadKey();
            if (IsControlC(key) || key.Key == ConsoleKey.Escape)
            {
                return null;
            }

            if (key.Key == ConsoleKey.Enter)
            {
                return buffer.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                {
                    buffer.Length--;
                }

                continue;
            }

            // Печатаемые символы (кириллица приходит через KeyChar при корректной InputEncoding).
            if (key.KeyChar != '\0' && !char.IsControl(key.KeyChar))
            {
                buffer.Append(key.KeyChar);
            }
        }
    }

    private IRenderable BuildMenuFooter(string title, IReadOnlyList<Choice> choices, int selected)
    {
        var grid = new Grid().AddColumn();
        grid.AddRow(new Markup($"[bold]{title}[/] [grey](↑/↓ — перемещение, Enter — выбрать)[/]"));

        var (start, count) = Window(choices.Count, selected);
        if (start > 0)
        {
            grid.AddRow(new Markup("[grey]…[/]"));
        }

        for (var i = start; i < start + count; i++)
        {
            grid.AddRow(new Markup(i == selected
                ? $"[black on yellow]▶ {choices[i].Label}[/]"
                : $"  {choices[i].Label}"));
        }

        if (start + count < choices.Count)
        {
            grid.AddRow(new Markup("[grey]…[/]"));
        }

        grid.AddRow(new Markup(LegendMarkup()));
        return WrapInPanel(grid, "Действие");
    }

    private IRenderable BuildListFooter(string title, IReadOnlyList<string> slots, int selected)
    {
        var grid = new Grid().AddColumn();
        grid.AddRow(new Markup($"[bold]{title}[/] [grey](↑/↓ — перемещение, Enter — загрузить, Esc — отмена)[/]"));

        var (start, count) = Window(slots.Count, selected);
        for (var i = start; i < start + count; i++)
        {
            grid.AddRow(new Markup(i == selected
                ? $"[black on yellow]▶ {MarkupSanitizer.Escape(slots[i])}[/]"
                : $"  {MarkupSanitizer.Escape(slots[i])}"));
        }

        return WrapInPanel(grid, "Сохранения");
    }

    private IRenderable BuildTextEntryFooter(string promptMarkup, string buffer)
    {
        var grid = new Grid().AddColumn();
        grid.AddRow(new Markup(promptMarkup));
        grid.AddRow(new Markup($"[yellow]›[/] {MarkupSanitizer.Escape(buffer)}[grey]▌[/]"));
        return WrapInPanel(grid, "Ввод");
    }

    private IRenderable BuildNoteFooter(string markup)
    {
        var grid = new Grid().AddColumn();
        grid.AddRow(new Markup(markup));
        return WrapInPanel(grid, "Подтверждение");
    }

    private IRenderable WrapInPanel(IRenderable content, string header)
        => new Panel(content) { Border = _shell.Border, Header = new PanelHeader(header) };

    private static string LegendMarkup()
    {
        var legend = string.Join(
            "  ",
            HotkeyMap.Legend.Select(pair => $"[bold]{HotkeyMap.KeyToText(pair.Key)}[/] {pair.Action}"));
        return $"{legend}  [bold]Esc[/] выход";
    }

    private static (int Start, int Count) Window(int total, int selected)
    {
        if (total <= MaxVisibleChoices)
        {
            return (0, total);
        }

        var start = Math.Clamp(selected - MaxVisibleChoices / 2, 0, total - MaxVisibleChoices);
        return (start, MaxVisibleChoices);
    }
}
