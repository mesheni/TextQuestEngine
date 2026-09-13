namespace TextQuestEngine.Core;

/// <summary>
/// Именованные цветовые темы сцены (@theme): имя темы → Spectre-цвет акцентов
/// (рамка/заголовок панели узла). <c>null</c> — акцент по умолчанию рендерера.
/// Специфично для рендера — только имена строк, без зависимости от Spectre.Console.
/// </summary>
public static class SceneThemes
{
    /// <summary>Имя темы по умолчанию (@theme default возвращает к ней).</summary>
    public const string Default = "default";

    /// <summary>Карта тем: имя → цвет акцента (имя Spectre-цвета).</summary>
    public static readonly IReadOnlyDictionary<string, string?> Accents =
        new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [Default] = null,
            ["danger"] = "red",
            ["calm"] = "green",
            ["mystery"] = "magenta",
            ["warning"] = "yellow",
        };

    /// <summary>Известна ли тема с таким именем.</summary>
    public static bool IsKnown(string name) => Accents.ContainsKey(name);
}
