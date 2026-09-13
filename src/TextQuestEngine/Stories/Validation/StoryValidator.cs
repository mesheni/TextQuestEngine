using TextQuestEngine.Core;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Validation;

/// <summary>
/// Валидация структуры истории: висячие таргеты выборов и Goto, тупики без пометки окончания,
/// best-effort проверка условий на неизвестные флаги/переменные/предметы, а также сцены:
/// неизвестные спикеры @say, темы @theme, цвета персонажей и наличие файлов ассетов.
/// Чистая проверка модели без мутаций; файлы ассетов проверяются только при заданном storyDir.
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
    /// <param name="storyDir">Папка истории для проверки ассетов сцены (art/, audio/);
    /// <c>null</c> — файлы ассетов не проверяются.</param>
    /// <returns>Отчёт с ошибками и предупреждениями.</returns>
    public ValidationReport Validate(StoryDocument story, string? storyDir = null)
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
        CheckCharacters(story, errors);

        var knownSpeakers = new HashSet<string>(story.CharactersOrEmpty.Select(c => c.Id), StringComparer.Ordinal);
        foreach (var (nodeId, node) in story.Nodes)
        {
            CheckScene(nodeId, node, story, knownSpeakers, storyDir, errors);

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
    /// Персонажи: уникальность id и валидность цвета (имя Spectre-цвета или hex).
    /// Дубликат id обычно ловит парсер; здесь — защита для программно собранных документов.
    /// </summary>
    private static void CheckCharacters(StoryDocument story, List<ValidationError> errors)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var character in story.CharactersOrEmpty)
        {
            if (!seen.Add(character.Id))
            {
                errors.Add(new ValidationError(
                    ValidationErrorLevel.Error,
                    $"Персонаж '{character.Id}' определён дважды.",
                    NodeId: string.Empty));
                continue;
            }

            if (character.Color is not null && !StyleParsing.IsValid(character.Color))
            {
                errors.Add(new ValidationError(
                    ValidationErrorLevel.Error,
                    $"У персонажа '{character.Id}' невалидный цвет '{character.Color}' — ожидается имя Spectre-цвета или hex вида #RRGGBB.",
                    NodeId: string.Empty));
            }
        }
    }

    /// <summary>
    /// Сцена узла: спикеры @say должны быть определены, темы @theme — известны,
    /// ассеты @art/@music/@sound (кроме «stop») — существовать (warning; только при заданном storyDir).
    /// </summary>
    private static void CheckScene(
        string nodeId,
        Node node,
        StoryDocument story,
        HashSet<string> knownSpeakers,
        string? storyDir,
        List<ValidationError> errors)
    {
        var missingAssets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in node.SceneOrEmpty)
        {
            switch (element)
            {
                case Say say when !knownSpeakers.Contains(say.SpeakerId):
                    errors.Add(new ValidationError(
                        ValidationErrorLevel.Error,
                        $"Реплика в узле '{nodeId}' ссылается на неопределённого персонажа '{say.SpeakerId}' — добавьте 'character {say.SpeakerId} \"Имя\"' на верхний уровень.",
                        nodeId));
                    break;

                case SceneDirective { Kind: SceneDirectiveKind.Theme } theme when !SceneThemes.IsKnown(theme.Argument):
                    errors.Add(new ValidationError(
                        ValidationErrorLevel.Error,
                        $"Узел '{nodeId}': неизвестная тема '{theme.Argument}' — доступны: {string.Join(", ", SceneThemes.Accents.Keys)}.",
                        nodeId));
                    break;

                case SceneDirective { Kind: SceneDirectiveKind.Art } art:
                    if (storyDir is not null && !File.Exists(Path.Combine(storyDir, "art", art.Argument + ".txt")))
                    {
                        missingAssets.Add($"арт «{art.Argument}» (art/{art.Argument}.txt)");
                    }

                    break;

                case SceneDirective { Kind: SceneDirectiveKind.Music or SceneDirectiveKind.Sound } audio when audio.Argument != "stop":
                    if (storyDir is not null
                        && !File.Exists(Path.Combine(storyDir, "audio", audio.Argument + ".wav"))
                        && !File.Exists(Path.Combine(storyDir, "audio", audio.Argument + ".mp3")))
                    {
                        var kind = audio.Kind == SceneDirectiveKind.Music ? "музыка" : "звук";
                        missingAssets.Add($"{kind} «{audio.Argument}» (audio/{audio.Argument}.wav|mp3)");
                    }

                    break;
            }
        }

        foreach (var asset in missingAssets)
        {
            errors.Add(new ValidationError(
                ValidationErrorLevel.Warning,
                $"Узел '{nodeId}': ассет не найден рядом с историей: {asset}.",
                nodeId,
                Warning: WarningLevel.MissingAsset));
        }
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
