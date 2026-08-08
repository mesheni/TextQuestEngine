using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Evaluator;

/// <summary>
/// Реализация применения сайд-эффектов: pattern-match по union <see cref="SideEffect"/> (exhaustive switch expression).
/// Чистая функция, без I/O и без мутации входного состояния.
/// </summary>
public sealed class SideEffectApplier : ISideEffectApplier
{
    /// <inheritdoc/>
    public GameState Apply(SideEffect effect, GameState state)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(state);

        return effect switch
        {
            SetFlag set => state.SetFlag(set.Flag, set.Value),
            // Выбран вариант «remove key»: ClearFlag удаляет ключ из словаря флагов,
            // а не пишет false (отсутствующий ключ и false семантически эквивалентны,
            // но снимок остаётся минимальным).
            ClearFlag clear => state.With(
                flags: state.Flags
                    .Where(pair => !string.Equals(pair.Key, clear.Flag, StringComparison.Ordinal))
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)),
            SetVar set => state.SetVar(set.Var, set.Value),
            // Строгий контракт историй: переменная должна быть инициализирована SetVar до IncVar.
            // (Отличается от GameState.IncVar, который дефолтит отсутствующую переменную в ноль.)
            IncVar inc => state.SetVar(inc.Var, VariableAccessor.RequireVar(state, inc.Var) + inc.Delta),
            AddItem add => state.AddItem(add.Item),
            RemoveItem remove => state.RemoveItem(remove.Item),
            Goto go => state.Goto(go.TargetNodeId),
            _ => throw new ArgumentOutOfRangeException(
                nameof(effect),
                effect.GetType(),
                $"Неизвестный тип сайд-эффекта: {effect.GetType().Name}."),
        };
    }
}
