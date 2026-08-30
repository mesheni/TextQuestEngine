namespace TextQuestEngine.Input;

/// <summary>
/// Карта хоткеев TUI (TuiInput): клавиши ДЕЙСТВИТЕЛЬНО привязаны в собственном цикле ввода.
/// Для menu-first ConsoleInput (--plain) хоткеев нет — там только стрелки/Enter/Esc
/// SelectionPrompt'а, поэтому эта легенда там не печатается.
/// </summary>
public static class HotkeyMap
{
    /// <summary>Легенда: клавиша → действие.</summary>
    public static IReadOnlyList<(ConsoleKey Key, string Action)> Legend { get; } =
    [
        (ConsoleKey.UpArrow, "предыдущий выбор"),
        (ConsoleKey.DownArrow, "следующий выбор"),
        (ConsoleKey.S, "сохранить"),
        (ConsoleKey.L, "загрузить"),
        (ConsoleKey.I, "инвентарь"),
        (ConsoleKey.H, "помощь"),
        (ConsoleKey.F, "ввод команды"),
        (ConsoleKey.Q, "выйти"),
    ];

    /// <summary>Текстовое представление клавиши для легенды.</summary>
    public static string KeyToText(ConsoleKey key)
        => key switch
        {
            ConsoleKey.UpArrow => "↑",
            ConsoleKey.DownArrow => "↓",
            ConsoleKey.Oem2 => "?",
            _ => key.ToString(),
        };
}
