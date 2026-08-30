using TextQuestEngine.Core;

namespace TextQuestEngine.Input;

/// <summary>
/// Справка движка: таблица глаголов free-text режима + легенда хoткеев, рендерится через
/// <see cref="IRenderer"/> (используется командой <c>Help</c> в цикле Engine).
/// </summary>
public static class HelpCommand
{
    /// <summary>Рендерит справку.</summary>
    /// <param name="renderer">Рендерер вывода.</param>
    /// <param name="ct">Токен отмены.</param>
    public static async Task RenderAsync(IRenderer renderer, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(renderer);

        await renderer.WriteMarkupAsync("[bold]Глаголы (free-text режим, клавиша F):[/]", ct);
        await renderer.WriteMarkupAsync("  look, l — осмотреться", ct);
        await renderer.WriteMarkupAsync("  inventory, inv, i — инвентарь", ct);
        await renderer.WriteMarkupAsync("  save [<slot>] — сохранить в слот (без имени — autosave)", ct);
        await renderer.WriteMarkupAsync("  load <slot> — загрузить из слота", ct);
        await renderer.WriteMarkupAsync("  quit, q — выйти", ct);
        await renderer.WriteMarkupAsync("  help, ? — эта справка", ct);
        await renderer.WriteMarkupAsync("  go <nodeId> — (зарезервировано, не работает)", ct);

        var legend = string.Join(
            "  ",
            HotkeyMap.Legend.Select(pair => $"[bold]{HotkeyMap.KeyToText(pair.Key)}[/] {pair.Action}"));
        await renderer.WriteMarkupAsync($"[bold]Хoткеи:[/] {legend}", ct);
    }
}
