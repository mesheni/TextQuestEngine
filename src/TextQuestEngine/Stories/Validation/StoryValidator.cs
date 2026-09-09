using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Validation;

/// <summary>
/// Валидация структуры истории: висячие таргеты выборов и Goto, тупики без пометки окончания,
/// best-effort проверка условий на неизвестные флаги/переменные/предметы.
/// Чистая проверка: без мутаций входной модели и без загрузки файлов.
/// </summary>
public sealed class StoryValidator
{
    /// <summary>
    /// Имя флага-маркера концовки (конвенция v1): узел-концовка помечается сайд-эффектом
    /// <c>SetFlag("ending", true)</c> на любом выборе, ведущем в этот узел.
    /// </summary>
    public const string EndingFlagName = "ending";

    /// <summary>Валидирует структуру истории.</summary>
    /// <param name="story">Иммутабельная модель истории.</param>
    /// <returns>Отчёт с ошибками и предупреждениями.</returns>
    public ValidationReport Validate(StoryDocument story)
    {
        ArgumentNullException.ThrowIfNull(story);

        var errors = new List<ValidationError>();

        // Стартовый узел — единственная точка входа: его отсутствие гарантирует ошибку рантайма.
        if (!story.Nodes.ContainsKey(story.StartNodeId))
        {
            errors.Add(new ValidationError(
                ValidationErrorLevel.Error,
                $"Стартовый узел '{story.StartNodeId}' отсутствует в nodes истории.",
                story.StartNodeId));
        }

        // Проход 1: собрать «написанные» имена (флаги/переменные/предметы) и узлы, помеченные как концовки.
        var writtenFlags = new HashSet<string>(StringComparer.Ordinal);
        var writtenVars = new HashSet<string>(StringComparer.Ordinal);
        var writtenItems = new HashSet<string>(StringComparer.Ordinal);
        var endingMarkedNodes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var node in story.Nodes.Values)
        {
            foreach (var choice in node.Choices)
            {
                foreach (var effect in choice.SideEffects)
                {
                    switch (effect)
                    {
                        case SetFlag set:
                            writtenFlags.Add(set.Flag);
                            if (string.Equals(set.Flag, EndingFlagName, StringComparison.Ordinal) && set.Value)
                            {
                                // Пометка концовки атрибутируется узлу ПРИЗЕМЛЕНИЯ
                                // (Goto-эффект игнорирует целевой узел выбора — как в Engine).
                                endingMarkedNodes.Add(ResolveLandedNodeId(choice));
                            }

                            break;
                        case ClearFlag clear:
                            writtenFlags.Add(clear.Flag);
                            break;
                        case SetVar set:
                            writtenVars.Add(set.Var);
                            break;
                        case IncVar inc:
                            writtenVars.Add(inc.Var);
                            break;
                        case AddItem add:
                            writtenItems.Add(add.Item);
                            break;
                        case RemoveItem remove:
                            writtenItems.Add(remove.Item);
                            break;
                    }
                }
            }
        }

        // Проход 2: проверки по узлам.
        // Пустые label не проверяем: guard конструктора Choice режет их ещё на загрузке
        // (ArgumentException ловится в Program как ошибка загрузки истории).
        foreach (var (nodeId, node) in story.Nodes)
        {
            var seenLabels = new HashSet<string>(StringComparer.Ordinal);
            foreach (var choice in node.Choices)
            {
                if (!seenLabels.Add(choice.Label))
                {
                    errors.Add(new ValidationError(
                        ValidationErrorLevel.Warning,
                        $"Выбор '{choice.Label}' в узле '{nodeId}' дублируется: одинаково подписанные варианты неразличимы для игрока.",
                        nodeId,
                        choice.Label,
                        WarningLevel.DuplicateChoiceLabel));
                }

                if (!story.Nodes.ContainsKey(choice.TargetNodeId))
                {
                    errors.Add(new ValidationError(
                        ValidationErrorLevel.Error,
                        $"Выбор '{choice.Label}' в узле '{nodeId}' ведёт в несуществующий узел '{choice.TargetNodeId}'.",
                        nodeId,
                        choice.Label));
                }

                foreach (var effect in choice.SideEffects)
                {
                    if (effect is Goto go && !story.Nodes.ContainsKey(go.TargetNodeId))
                    {
                        errors.Add(new ValidationError(
                            ValidationErrorLevel.Error,
                            $"Сайд-эффект Goto выбора '{choice.Label}' в узле '{nodeId}' ведёт в несуществующий узел '{go.TargetNodeId}'.",
                            nodeId,
                            choice.Label));
                    }
                }

                if (choice.Condition is not null)
                {
                    CheckUnknownReference(choice, choice.Condition, nodeId, errors, writtenFlags, writtenVars, writtenItems);
                }
            }

            // Тупик: ноль выборов (терминальный узел) или все выборы ведут в сам узел (самоссылающийся цикл).
            var isDeadEnd = node.Choices.All(choice => choice.TargetNodeId == node.Id);
            if (isDeadEnd && !endingMarkedNodes.Contains(nodeId))
            {
                errors.Add(new ValidationError(
                    ValidationErrorLevel.Warning,
                    $"Узел '{nodeId}' — тупик без пометки окончания: добавьте SetFlag(\"{EndingFlagName}\", true) на выборе, ведущем в этот узел.",
                    nodeId,
                    Warning: WarningLevel.MissingEndingFlag));
            }
        }

        return new ValidationReport(errors);
    }

    /// <summary>
    /// Узел приземления выбора: последний Goto-эффект перекрывает целевой узел выбора —
    /// семантика должна совпадать с <c>Engine.ApplyChoice</c>.
    /// </summary>
    private static string ResolveLandedNodeId(Choice choice)
        => choice.SideEffects.OfType<Goto>().LastOrDefault()?.TargetNodeId ?? choice.TargetNodeId;

    /// <summary>
    /// Best-effort проверка условия: если имя флага/переменной/предмета нигде в истории не «пишется»
    /// (SetFlag/ClearFlag, SetVar/IncVar, AddItem/RemoveItem), условие, скорее всего, никогда не выполнится.
    /// Полное обнаружение невозможно (состояние может прийти из сохранений), поэтому — только предупреждение.
    /// Составные условия (All/Any/Not) обходятся рекурсивно до листьев.
    /// </summary>
    private static void CheckUnknownReference(
        Choice choice,
        Condition condition,
        string nodeId,
        List<ValidationError> errors,
        HashSet<string> writtenFlags,
        HashSet<string> writtenVars,
        HashSet<string> writtenItems)
    {
        switch (condition)
        {
            case All all:
                foreach (var sub in all.Conditions)
                {
                    CheckUnknownReference(choice, sub, nodeId, errors, writtenFlags, writtenVars, writtenItems);
                }

                break;
            case Any any:
                foreach (var sub in any.Conditions)
                {
                    CheckUnknownReference(choice, sub, nodeId, errors, writtenFlags, writtenVars, writtenItems);
                }

                break;
            case Not not:
                CheckUnknownReference(choice, not.Condition, nodeId, errors, writtenFlags, writtenVars, writtenItems);
                break;
            default:
                CheckUnknownLeaf(choice, condition, nodeId, errors, writtenFlags, writtenVars, writtenItems);
                break;
        }
    }

    /// <summary>Проверка листового условия: единственный известный флаг/переменная/предмет.</summary>
    private static void CheckUnknownLeaf(
        Choice choice,
        Condition condition,
        string nodeId,
        List<ValidationError> errors,
        HashSet<string> writtenFlags,
        HashSet<string> writtenVars,
        HashSet<string> writtenItems)
    {
        var (kind, name, written) = condition switch
        {
            FlagIsSet flag => ("флаг", flag.Flag, writtenFlags),
            VarEq eq => ("переменную", eq.Var, writtenVars),
            VarGt gt => ("переменную", gt.Var, writtenVars),
            VarLt lt => ("переменную", lt.Var, writtenVars),
            HasItem item => ("предмет", item.Item, writtenItems),
            _ => throw new ArgumentOutOfRangeException(
                nameof(condition),
                condition.GetType(),
                $"Неизвестный тип условия: {condition.GetType().Name}."),
        };

        if (!written.Contains(name))
        {
            errors.Add(new ValidationError(
                ValidationErrorLevel.Warning,
                $"Условие выбора '{choice.Label}' в узле '{nodeId}' ссылается на {kind} '{name}', который нигде в истории не устанавливается (best-effort проверка).",
                nodeId,
                choice.Label,
                WarningLevel.UnknownConditionReference));
        }
    }
}
