using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Core;

/// <summary>
/// Ввод игрока. Реализация — ConsoleInput (T11): меню выборов с хоткеями.
/// </summary>
public interface IInput
{
    /// <summary>
    /// Читает команду игрока: выбор варианта или системную команду (инвентарь, сохранение и т.п.).
    /// </summary>
    /// <param name="available">Выборы, выжившие после фильтрации условий (непустой список).</param>
    /// <param name="state">Текущее состояние игры.</param>
    Command ReadCommand(IReadOnlyList<Choice> available, GameState state);

    /// <summary>Читает свободный текст (питает free-text парсер команд в T12).</summary>
    /// <param name="prompt">Подсказка перед вводом.</param>
    /// <returns>Введённый текст, либо <c>null</c>, если ввод отменён.</returns>
    string? ReadText(string prompt);
}
