using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Evaluator;

/// <summary>
/// Применение сайд-эффектов выбора к состоянию игры.
/// </summary>
public interface ISideEffectApplier
{
    /// <summary>
    /// Возвращает новое состояние после применения эффекта.
    /// Чистая функция: входное состояние не мутируется.
    /// </summary>
    /// <param name="effect">Сайд-эффект для применения.</param>
    /// <param name="state">Состояние игры.</param>
    /// <returns>Новое состояние игры.</returns>
    /// <exception cref="KeyNotFoundException">Числовая переменная, на которую ссылается эффект, не установлена.</exception>
    GameState Apply(SideEffect effect, GameState state);
}
