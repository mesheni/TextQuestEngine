using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Input;

/// <summary>
/// Обёртка <see cref="IInput"/>: перед делегированием базовому вводу выдаёт заранее
/// поставленные команды. Используется для «Продолжить» из главного меню — первой
/// командой подаётся <see cref="Load"/>, который движок обрабатывает штатным путём
/// (включая обработку повреждённых/чужих слотов: сообщение и старт с начала).
/// </summary>
public sealed class PrefacedInput : IInput
{
    private readonly IInput _inner;
    private readonly Queue<Command> _pending;

    /// <summary>Создаёт обёртку над базовым вводом.</summary>
    /// <param name="inner">Базовый ввод (консоль/TUI).</param>
    /// <param name="commands">Команды, которые выдаются раньше базового ввода.</param>
    public PrefacedInput(IInput inner, params Command[] commands)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _pending = new Queue<Command>(commands);
    }

    /// <inheritdoc/>
    public Command ReadCommand(IReadOnlyList<Choice> available, GameState state)
        => _pending.Count > 0
            ? _pending.Dequeue()
            : _inner.ReadCommand(available, state);

    /// <inheritdoc/>
    public string? ReadText(string prompt) => _inner.ReadText(prompt);
}
