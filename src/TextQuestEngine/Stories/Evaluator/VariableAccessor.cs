using TextQuestEngine.Core;

namespace TextQuestEngine.Stories.Evaluator;

/// <summary>
/// Внутренний общий доступ к переменным состояния с единым строгим контрактом:
/// числовые переменные никогда не дефолтятся молча — отсутствующая переменная даёт
/// <see cref="KeyNotFoundException"/>.
/// </summary>
internal static class VariableAccessor
{
    /// <summary>Возвращает значение переменной или бросает <see cref="KeyNotFoundException"/>, если она не установлена.</summary>
    /// <param name="state">Состояние игры.</param>
    /// <param name="name">Имя переменной.</param>
    /// <exception cref="KeyNotFoundException">Переменная <paramref name="name"/> не установлена.</exception>
    public static int RequireVar(GameState state, string name)
        => state.Vars.TryGetValue(name, out var value)
            ? value
            : throw new KeyNotFoundException($"Переменная '{name}' не установлена в состоянии игры.");
}
