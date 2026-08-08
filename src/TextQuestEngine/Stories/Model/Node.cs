namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Узел графа истории: фрагмент повествования и набор выборов игрока.
/// </summary>
/// <param name="Id">Уникальный в пределах истории идентификатор узла.</param>
/// <param name="Title">Заголовок узла (например, название локации).</param>
/// <param name="Body">Текст повествования узла.</param>
/// <param name="Choices">Выборы, доступные игроку в этом узле. Может быть пустым — терминальный узел.</param>
public sealed record Node(
    string Id,
    string Title,
    string Body,
    IReadOnlyList<Choice> Choices);
