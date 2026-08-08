namespace TextQuestEngine.Input;

/// <summary>
/// Карта хoткеев (легенда для игрока). ПРИМЕЧАНИЕ (факт Spectre.Console 0.57.2):
/// <c>SelectionPrompt&lt;T&gt;</c> не поддерживает привязку клавиш (KeyBindings отсутствует),
/// поэтому клавиши используются как информационная легенда; фактический выход из меню — Escape,
/// а системные команды достижимы через free-text парсер (T12).
/// </summary>
public static class HotkeyMap
{
    /// <summary>Легенда: клавиша → действие.</summary>
    public static IReadOnlyList<(ConsoleKey Key, string Action)> Legend { get; } =
    [
        (ConsoleKey.Q, "выйти"),
        (ConsoleKey.I, "инвентарь"),
        (ConsoleKey.L, "осмотреться"),
        (ConsoleKey.S, "сохранить"),
        (ConsoleKey.Oem2, "помощь"),
    ];

    /// <summary>Текстовое представление клавиши для легенды.</summary>
    public static string KeyToText(ConsoleKey key)
        => key switch
        {
            ConsoleKey.Oem2 => "?",
            _ => key.ToString(),
        };
}
