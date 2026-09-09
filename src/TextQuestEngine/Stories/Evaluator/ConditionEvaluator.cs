using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Evaluator;

/// <summary>
/// Реализация оценки условий: pattern-match по union <see cref="Condition"/> (exhaustive switch expression).
/// Чистая функция, без I/O и без мутации входного состояния.
/// </summary>
public sealed class ConditionEvaluator : IConditionEvaluator
{
    /// <inheritdoc/>
    public bool Evaluate(Condition condition, GameState state)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(state);

        return condition switch
        {
            // Отсутствующий флаг считается снятым: false без исключения.
            FlagIsSet flag => state.Flags.TryGetValue(flag.Flag, out var value) && value,
            // Числовые переменные никогда не дефолтятся молча: отсутствующая -> KeyNotFoundException.
            VarEq eq => VariableAccessor.RequireVar(state, eq.Var) == eq.Value,
            VarGt gt => VariableAccessor.RequireVar(state, gt.Var) > gt.Value,
            VarLt lt => VariableAccessor.RequireVar(state, lt.Var) < lt.Value,
            HasItem item => state.Inventory.Contains(item.Item),
            // Составные условия: вложенность произвольной глубины.
            // Вложенные Var-условия соблюдают тот же строгий контракт (отсутствующая переменная -> исключение).
            All all => all.Conditions.All(sub => Evaluate(sub, state)),
            Any any => any.Conditions.Any(sub => Evaluate(sub, state)),
            Not not => !Evaluate(not.Condition, state),
            _ => throw new ArgumentOutOfRangeException(
                nameof(condition),
                condition.GetType(),
                $"Неизвестный тип условия: {condition.GetType().Name}."),
        };
    }
}
