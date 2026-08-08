namespace TextQuestEngine.Core;

/// <summary>
/// Стиль рамки панели. Spectre-свободный: SpectreConsoleRenderer (T9) маппит его
/// в <c>Spectre.Console.BoxBorder</c>. Решение зафиксировано планом — не менять.
/// </summary>
public enum PanelBorderStyle
{
    /// <summary>Скруглённая рамка.</summary>
    Rounded,

    /// <summary>Двойная рамка.</summary>
    Double,

    /// <summary>Одинарная рамка.</summary>
    Single,

    /// <summary>Жирная рамка.</summary>
    Heavy,

    /// <summary>Без рамки.</summary>
    None,
}

/// <summary>
/// Настройки рендеринга.
/// </summary>
/// <param name="TypewriterMsPerChar">Задержка эффекта печатной машинки, мс на символ (0 — мгновенно).</param>
/// <param name="PanelBorderStyle">Стиль рамки панелей.</param>
/// <param name="EnableColor"><c>false</c> — отключить цветовой markup (например, в тестах).</param>
public sealed record RendererOptions(
    int TypewriterMsPerChar = 12,
    PanelBorderStyle PanelBorderStyle = PanelBorderStyle.Rounded,
    bool EnableColor = true);
