namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Выбор игрока в узле: переход в целевой узел, опционально ограниченный условием
/// и сопровождаемый сайд-эффектами.
/// Иммутабелен; поддерживает <c>with</c>-выражения.
/// </summary>
public sealed record Choice
{
    /// <summary>
    /// Создаёт выбор с проверкой метки.
    /// </summary>
    /// <param name="label">Метка выбора, отображаемая игроку. Не может быть пустой.</param>
    /// <param name="targetNodeId">Id узла, в который ведёт выбор.</param>
    /// <param name="condition">Условие доступности выбора, либо <c>null</c>, если выбор всегда доступен.</param>
    /// <param name="sideEffects">Сайд-эффекты, применяемые при выборе. Может быть пустым.</param>
    /// <exception cref="ArgumentException">Метка <paramref name="label"/> пуста или состоит из пробелов.</exception>
    public Choice(string label, string targetNodeId, Condition? condition, IReadOnlyList<SideEffect> sideEffects)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            throw new ArgumentException("Метка выбора не может быть пустой.", nameof(label));
        }

        Label = label;
        TargetNodeId = targetNodeId;
        Condition = condition;
        SideEffects = sideEffects;
    }

    /// <summary>Метка выбора, отображаемая игроку.</summary>
    public string Label { get; init; }

    /// <summary>Id узла, в который ведёт выбор.</summary>
    public string TargetNodeId { get; init; }

    /// <summary>Условие доступности выбора, либо <c>null</c>, если выбор всегда доступен.</summary>
    public Condition? Condition { get; init; }

    /// <summary>Сайд-эффекты, применяемые при выборе.</summary>
    public IReadOnlyList<SideEffect> SideEffects { get; init; }
}
