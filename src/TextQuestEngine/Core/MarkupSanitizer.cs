namespace TextQuestEngine.Core;

/// <summary>
/// Экранирование литерального текста под markup-вывод рендерера: '[' дублируется в '[['
/// (конвенция экранирования Spectre), чтобы пути, имена слотов и тексты исключений
/// не интерпретировались как теги и не ломали рендер.
/// </summary>
public static class MarkupSanitizer
{
    /// <summary>Экранирует литеральный текст для безопасной вставки в markup-строку.</summary>
    public static string Escape(string? text) => text?.Replace("[", "[[") ?? string.Empty;
}
