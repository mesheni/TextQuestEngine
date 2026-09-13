namespace TextQuestEngine.Stories.Validation;

/// <summary>Уровень ошибки валидации.</summary>
public enum ValidationErrorLevel
{
    /// <summary>Ошибка: история не должна запускаться с такой структурой.</summary>
    Error,

    /// <summary>Предупреждение: потенциальная проблема авторской структуры, не блокирует запуск.</summary>
    Warning,
}

/// <summary>Код предупреждения валидации.</summary>
public enum WarningLevel
{
    /// <summary>Узел-тупик (ноль выборов или все выборы ведут в него самого) не помечен как концовка.</summary>
    MissingEndingFlag,

    /// <summary>Условие выбора ссылается на флаг/переменную/предмет, который нигде в истории не устанавливается (best-effort).</summary>
    UnknownConditionReference,

    /// <summary>В узле есть несколько выборов с одинаковым label — они неразличимы для игрока.</summary>
    DuplicateChoiceLabel,

    /// <summary>Ассет сцены (арт или аудиофайл из @art/@music/@sound) не найден рядом с историей.</summary>
    MissingAsset,
}

/// <summary>Одна ошибка или предупреждение валидации.</summary>
/// <param name="Level">Уровень: ошибка или предупреждение.</param>
/// <param name="Message">Человекочитаемое описание.</param>
/// <param name="NodeId">Id узла, к которому относится проблема.</param>
/// <param name="ChoiceLabel">Метка выбора, к которому относится проблема (для ошибок выбора).</param>
/// <param name="Warning">Код предупреждения, если <paramref name="Level"/> — Warning.</param>
public sealed record ValidationError(
    ValidationErrorLevel Level,
    string Message,
    string NodeId,
    string? ChoiceLabel = null,
    WarningLevel? Warning = null);

/// <summary>Результат валидации истории: список ошибок и предупреждений.</summary>
/// <param name="Errors">Все найденные ошибки и предупреждения.</param>
public sealed record ValidationReport(IReadOnlyList<ValidationError> Errors)
{
    /// <summary><c>true</c>, если найдена хотя бы одна ошибка (не предупреждение).</summary>
    public bool HasErrors => Errors.Any(error => error.Level == ValidationErrorLevel.Error);

    /// <summary>Только предупреждения.</summary>
    public IReadOnlyList<ValidationError> Warnings =>
        Errors.Where(error => error.Level == ValidationErrorLevel.Warning).ToList();
}
