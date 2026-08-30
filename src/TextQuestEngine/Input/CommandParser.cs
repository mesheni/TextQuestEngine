using TextQuestEngine.Core;

namespace TextQuestEngine.Input;

/// <summary>
/// Парсер свободного текста формы <c>&lt;verb&gt; [&lt;object&gt;]</c> (case-insensitive).
/// Питается из <see cref="IInput.ReadText"/> (T11) в free-text режиме ввода (не дефолтный
/// menu-first режим). Глаголы маппятся ТОЛЬКО на подтипы <see cref="Command"/> union (T7):
/// <c>look/l</c>, <c>inventory/inv/i</c>, <c>save [&lt;slot&gt;]</c>, <c>load &lt;slot&gt;</c>,
/// <c>quit/q</c>, <c>help/?</c>, <c>go &lt;nodeId&gt;</c> (алиас).
/// </summary>
public sealed class CommandParser
{
    private readonly IRenderer _renderer;

    /// <summary>Создаёт парсер; рендерер нужен для подсказок по формам известных глаголов.</summary>
    public CommandParser(IRenderer renderer)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
    }

    /// <summary>Разбирает свободный текст в команду движка.</summary>
    /// <param name="text">Введённый текст (может быть пустым).</param>
    /// <param name="ct">Токен отмены.</param>
    /// <returns>Команда из union T7; <c>Choose</c> здесь никогда не возвращается (только через меню).</returns>
    public async Task<Command> ParseAsync(string text, CancellationToken ct = default)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            // Пустой/whitespace ввод — no-op.
            return new IgnoredCommand();
        }

        var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var verb = parts[0].ToLowerInvariant();
        var rest = string.Join(' ', parts.Skip(1));

        return verb switch
        {
            "look" or "l" => new Look(),
            "inventory" or "inv" or "i" => new Inventory(),
            "save" => new Save(rest.Length == 0 ? null : rest),
            "load" when rest.Length > 0 => new Load(rest),
            // Голые "load"/"go": подсказка по форме уже говорит игроку всё нужное —
            // второе «Неизвестная команда» поверх подсказки было бы шумом (IgnoredCommand = no-op).
            "load" => await HintAsync("load <slot>", ct),
            "quit" or "q" => new Quit(),
            "help" or "?" => new Help(),
            "go" when rest.Length == 0 => await HintAsync("go <nodeId>", ct),
            // "go <nodeId>" (алиас): Go-команды в union нет (T7 фиксирован) —
            // форма распознаётся, но маппится в UnknownCommand (зарезервировано на будущее).
            _ => new UnknownCommand(trimmed),
        };
    }

    private async Task<Command> HintAsync(string hint, CancellationToken ct)
    {
        await _renderer.WriteMarkupAsync($"Подсказка: {hint}", ct);
        return new IgnoredCommand();
    }
}
