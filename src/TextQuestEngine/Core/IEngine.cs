namespace TextQuestEngine.Core;

/// <summary>
/// Цикл движка: input -&gt; update -&gt; render до завершения, выхода или ошибки.
/// Зависит только от IRenderer/IInput/ISaveManager — без Spectre.
/// </summary>
public interface IEngine
{
    /// <summary>Текущее состояние игры (снимок после последнего обновления).</summary>
    GameState State { get; }

    /// <summary>Запускает игровой цикл до завершения, выхода или ошибки.</summary>
    Task<EngineResult> RunAsync();
}
