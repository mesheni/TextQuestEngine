namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Персонаж истории: участник диалогов, отображается в репликах как «Имя: текст».
/// </summary>
/// <param name="Id">Уникальный в пределах истории идентификатор (используется в <c>@say</c>).</param>
/// <param name="Name">Отображаемое имя персонажа.</param>
/// <param name="Color">Spectre-цвет имени (имя цвета или hex «#RRGGBB»); <c>null</c> — акцентный цвет темы.</param>
public sealed record Character(string Id, string Name, string? Color = null);
