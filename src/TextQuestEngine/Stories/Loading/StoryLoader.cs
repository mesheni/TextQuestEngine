using System.Text.Json;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Script;

namespace TextQuestEngine.Stories.Loading;

/// <summary>
/// Загрузка историй в иммутабельную модель. Формат выбирается по расширению файла:
/// <c>.story</c> — сценарный формат (см. StoryScriptParser), остальное — JSON v1 (story.json,
/// camelCase, узлы — словарь «id узла → узел», union'ы Condition/SideEffect через <c>$type</c>).
/// Валидация ссылок (висячие target, отсутствующий стартовый узел) — отдельный этап, здесь не выполняется.
/// </summary>
public sealed class StoryLoader
{
    /// <summary>Расширение файлов сценарного формата.</summary>
    public const string ScriptExtension = ".story";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>Загружает историю из файла: <c>.story</c> — сценарный формат, иначе JSON v1.</summary>
    /// <param name="storyPath">Путь к story.story или story.json.</param>
    /// <returns>Иммутабельная модель истории.</returns>
    /// <exception cref="FileNotFoundException">Файл <paramref name="storyPath"/> не существует.</exception>
    /// <exception cref="StoryScriptException">Сценарий .story повреждён (с координатами строки/колонки).</exception>
    /// <exception cref="JsonException">JSON повреждён или содержит неизвестный <c>$type</c>.</exception>
    /// <exception cref="InvalidOperationException">Отсутствует обязательное поле <c>startNodeId</c> (JSON).</exception>
    public StoryDocument Load(string storyPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(storyPath);

        var fullPath = Path.GetFullPath(storyPath);
        var text = File.ReadAllText(fullPath);
        return Path.GetExtension(fullPath).Equals(ScriptExtension, StringComparison.OrdinalIgnoreCase)
            ? LoadFromScript(text, Path.GetFileName(fullPath))
            : LoadFromJson(text, Path.GetDirectoryName(fullPath));
    }

    /// <summary>Загружает историю из исходника .story.</summary>
    /// <param name="script">Содержимое .story-файла.</param>
    /// <param name="fileName">Имя файла для сообщений об ошибках.</param>
    /// <returns>Иммутабельная модель истории.</returns>
    /// <exception cref="StoryScriptException">Синтаксическая ошибка с координатами строки/колонки.</exception>
    public StoryDocument LoadFromScript(string script, string? fileName = null)
        => new StoryScriptParser().Parse(script, fileName);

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
    private static Guid ResolveStoryId(string id) => StoryIds.Resolve(id);
}
