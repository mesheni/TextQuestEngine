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
public sealed record StoryDocument(
    Guid Id,
    string Title,
    string Author,
    string StartNodeId,
    IReadOnlyDictionary<string, Node> Nodes,
    string StringId = "");
