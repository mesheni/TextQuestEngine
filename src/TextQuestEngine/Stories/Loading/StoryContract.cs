using System.Text.Json.Serialization;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Loading;

/// <summary>
/// DTO v1-формата story.json: стабильный контракт сериализации, отличный от внутренней модели.
/// Поля узлов не содержат id — id узла берётся из ключа словаря <see cref="Nodes"/>.
/// Имена <c>target</c> и <c>effects</c> зафиксированы явно (не совпадают с camelCase имён модели).
/// </summary>
internal sealed class StoryContract
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public string Author { get; set; } = "";

    public string? StartNodeId { get; set; }

    public Dictionary<string, NodeContract>? Nodes { get; set; }

    /// <summary>DTO узла v1-формата: id узла — ключ в <see cref="Nodes"/>.</summary>
    public sealed class NodeContract
    {
        public string Title { get; set; } = "";

        public string Body { get; set; } = "";

        public List<ChoiceContract> Choices { get; set; } = new();
    }

    /// <summary>DTO выбора v1-формата: цель — <c>target</c>, эффекты — <c>effects</c>.</summary>
    public sealed class ChoiceContract
    {
        public string Label { get; set; } = "";

        [JsonPropertyName("target")]
        public string TargetNodeId { get; set; } = "";

        public Condition? Condition { get; set; }

        [JsonPropertyName("effects")]
        public List<SideEffect> SideEffects { get; set; } = new();
    }
}
