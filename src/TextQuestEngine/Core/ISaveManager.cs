using TextQuestEngine.Core;

namespace TextQuestEngine.Core;

/// <summary>
/// Управление сохранениями: снимки GameState в именованных слотах. Реализация — SaveManager (T8).
/// </summary>
public interface ISaveManager
{
    /// <summary>Сохраняет снимок состояния в слот.</summary>
    /// <param name="state">Снимок состояния.</param>
    /// <param name="slotName">Имя слота.</param>
    /// <returns>Куда сохранено (например, путь к файлу).</returns>
    string Save(GameState state, string slotName);

    /// <summary>Загружает снимок состояния из слота.</summary>
    /// <param name="slotName">Имя слота.</param>
    /// <returns>Снимок, либо <c>null</c>, если слот не существует.</returns>
    GameState? Load(string slotName);

    /// <summary>Список существующих слотов.</summary>
    IReadOnlyList<string> ListSlots();

    /// <summary>Удаляет слот.</summary>
    /// <param name="slotName">Имя слота.</param>
    void Delete(string slotName);
}
