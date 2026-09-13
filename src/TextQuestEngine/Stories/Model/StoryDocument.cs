namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Документ истории: корневой контейнер node-graph модели.
/// Содержит метаданные (Id, Title, Author), id стартового узла и словарь всех узлов по их id.
/// </summary>
/// <param name="Id">Уникальный идентификатор истории.</param>
/// <param name="Title">Название истории.</param>
/// <param name="Author">Автор истории.</param>
/// <param name="StartNodeId">Id узла, с которого начинается прохождение.</param>
/// <param name="Nodes">Все узлы истории, ключ — <see cref="Node.Id"/>.</param>
/// <param name="StringId">Исходный строковый id из story.json (до преобразования в <see cref="Id"/>).
/// Пустая строка допустима для документов, сконструированных вручную (без загрузки из файла).</param>
/// <param name="Characters">Персонажи истории (участники диалогов <c>@say</c>);
/// <c>null</c> для историй без персонажей. Список (а не словарь) — чтобы сохранить
/// структурное равенство record'ов.</param>
public sealed record StoryDocument(
    Guid Id,
    string Title,
    string Author,
    string StartNodeId,
    IReadOnlyDictionary<string, Node> Nodes,
    string StringId = "",
    IReadOnlyList<Character>? Characters = null)
{
    /// <summary>Персонажи истории; пустой список, если персонажей нет.</summary>
    public IReadOnlyList<Character> CharactersOrEmpty => Characters ?? Array.Empty<Character>();

    /// <summary>Ищет персонажа по id; <c>null</c>, если персонаж не определён.</summary>
    public Character? FindCharacter(string id) =>
        CharactersOrEmpty.FirstOrDefault(c => c.Id == id);
}
