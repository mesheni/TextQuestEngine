using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Evaluator;

/// <summary>
/// Оценка условий доступности выбора над состоянием игры.
/// </summary>
public interface IConditionEvaluator
{
    /// <summary>
    /// Оценивает условие против состояния игры.
    /// Чистая функция: входное состояние не мутируется.
    /// </summary>
    /// <param name="condition">Условие для оценки.</param>
    /// <param name="state">Состояние игры.</param>
    /// <returns><c>true</c>, если условие выполнено.</returns>
    /// <exception cref="KeyNotFoundException">Числовая переменная, на которую ссылается условие, не установлена.</exception>
    bool Evaluate(Condition condition, GameState state);
}
