using Spectre.Console;

namespace TextQuestEngine.Rendering;

/// <summary>
/// Валидация/разбор Spectre-стилей (имена цветов и hex «#RRGGBB»).
/// Используется валидатором историй и композером сцен через инъекцию делегата
/// (чтобы Stories/Core не зависели от Spectre напрямую).
/// </summary>
public static class StyleParsing
{
    /// <summary>Разбирает строку стиля Spectre; <c>null</c> — невалидно.</summary>
    public static Style? TryParse(string styleText)
    {
        if (string.IsNullOrWhiteSpace(styleText))
        {
            return null;
        }

        try
        {
            return Style.Parse(styleText);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Валиден ли стиль (имя цвета, hex, «bold red» и т.п.).</summary>
    public static bool IsValid(string styleText) => TryParse(styleText) is not null;
}
