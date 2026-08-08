using TextQuestEngine.Core;

namespace TextQuestEngine.Core.Saving;

/// <summary>
/// Снимок сохранения, схема v1. Сериализуется System.Text.Json с camelCase-политикой.
/// Версионирование схемы: при изменении формата вводится новая версия с маппингом миграции.
/// </summary>
/// <param name="SchemaVersion">Версия схемы (текущая — 1).</param>
/// <param name="StoryId">Id истории, к которой относится снимок (<c>StoryDocument.Id.ToString()</c>).</param>
/// <param name="SavedAt">Момент сохранения (UTC).</param>
/// <param name="State">Снимок состояния игры. StoryDocument намеренно НЕ сериализуется.</param>
public sealed record SaveSnapshotV1(
    int SchemaVersion = 1,
    string StoryId = "",
    DateTime SavedAt = default,
    GameState? State = null);
