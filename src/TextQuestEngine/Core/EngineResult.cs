namespace TextQuestEngine.Core;

/// <summary>Исход цикла движка.</summary>
public enum EngineResult
{
    /// <summary>История завершена: достигнут терминальный узел (END-маркер показан).</summary>
    Finished,

    /// <summary>Игрок вышел из игры.</summary>
    Quit,

    /// <summary>Ошибка исполнения (например, текущий узел отсутствует в истории).</summary>
    Error,
}
