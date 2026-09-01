using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Loading;

/// <summary>
/// Загрузка историй из JSON v1-формата (story.json) в иммутабельную модель.
/// Формат: camelCase-имена, узлы — словарь «id узла → узел», выборы содержат <c>target</c> и <c>effects</c>,
/// union'ы Condition/SideEffect — через полиморфный дискриминатор <c>$type</c>.
/// Валидация ссылок (висячие target, отсутствующий стартовый узел) — отдельный этап, здесь не выполняется.
/// </summary>
public sealed class StoryLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>Загружает историю из JSON-файла.</summary>
    /// <param name="jsonPath">Путь к story.json.</param>
    /// <returns>Иммутабельная модель истории.</returns>
    /// <exception cref="FileNotFoundException">Файл <paramref name="jsonPath"/> не существует.</exception>
    /// <exception cref="JsonException">JSON повреждён или содержит неизвестный <c>$type</c>.</exception>
    /// <exception cref="InvalidOperationException">Отсутствует обязательное поле <c>startNodeId</c>.</exception>
    public StoryDocument Load(string jsonPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(jsonPath);

        var fullPath = Path.GetFullPath(jsonPath);
        return LoadFromJson(File.ReadAllText(fullPath), Path.GetDirectoryName(fullPath));
    }

    /// <summary>Загружает историю из JSON-строки.</summary>
    /// <param name="json">Содержимое story.json v1.</param>
    /// <param name="basePath">Базовый путь (зарезервирован для будущих референсов ассетов).</param>
    /// <returns>Иммутабельная модель истории.</returns>
    /// <exception cref="JsonException">JSON повреждён или содержит неизвестный <c>$type</c>.</exception>
    /// <exception cref="InvalidOperationException">Отсутствует обязательное поле <c>startNodeId</c>.</exception>
    public StoryDocument LoadFromJson(string json, string? basePath = null)
    {
        ArgumentNullException.ThrowIfNull(json);

        var contract = JsonSerializer.Deserialize<StoryContract>(json, Options)
            ?? throw new InvalidOperationException("Story JSON не содержит объекта истории (null).");

        if (string.IsNullOrWhiteSpace(contract.StartNodeId))
        {
            throw new InvalidOperationException("В story JSON отсутствует обязательное поле 'startNodeId'.");
        }

        return MapToModel(contract);
    }

    private static StoryDocument MapToModel(StoryContract contract)
    {
        var nodes = (contract.Nodes ?? new Dictionary<string, StoryContract.NodeContract>())
            .ToDictionary(
                pair => pair.Key,
                pair => new Node(
                    Id: pair.Key,
                    Title: pair.Value.Title,
                    Body: pair.Value.Body,
                    Choices: (pair.Value.Choices ?? [])
                        .Select(choice => new Choice(
                            label: choice.Label,
                            targetNodeId: choice.TargetNodeId,
                            condition: choice.Condition,
                            sideEffects: (IReadOnlyList<SideEffect>)(choice.SideEffects ?? [])))
                        .ToList()),
                StringComparer.Ordinal);

        return new StoryDocument(
            Id: ResolveStoryId(contract.Id),
            Title: contract.Title,
            Author: contract.Author,
            StartNodeId: contract.StartNodeId!,
            Nodes: nodes,
            StringId: contract.Id);
    }

    /// <summary>
    /// Преобразует строковый id истории в Guid: валидный GUID используется как есть,
    /// иначе — детерминированный Guid (MD5 от строки), чтобы id был стабилен между загрузками.
    /// </summary>
    private static Guid ResolveStoryId(string id)
        => Guid.TryParse(id, out var guid)
            ? guid
            : new Guid(MD5.HashData(Encoding.UTF8.GetBytes(id)));
}
