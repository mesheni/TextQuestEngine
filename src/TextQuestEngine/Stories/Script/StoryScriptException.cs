namespace TextQuestEngine.Stories.Script;

/// <summary>
/// Ошибка разбора .story-сценария с координатами места (строка и колонка, отсчёт с единицы).
/// Наследует <see cref="InvalidOperationException"/>: обработчики ошибок загрузки историй
/// (GameApp, StoryCatalog) ловят базовый тип — отдельные catch-ветки не требуются.
/// </summary>
public sealed class StoryScriptException : InvalidOperationException
{
    /// <summary>Строка с ошибкой (с единицы).</summary>
    public int Line { get; }

    /// <summary>Колонка с ошибкой (с единицы).</summary>
    public int Column { get; }

    internal StoryScriptException(int line, int column, string fileName, string message)
        : base($"{fileName}({line},{column}): {message}")
    {
        Line = line;
        Column = column;
    }
}
