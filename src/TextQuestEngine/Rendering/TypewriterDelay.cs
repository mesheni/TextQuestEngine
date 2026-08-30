namespace TextQuestEngine.Rendering;

/// <summary>
/// Задержка эффекта печатной машинки, разделяемая потоковым рендерером и TUI-шеллом.
/// </summary>
internal static class TypewriterDelay
{
    /// <summary>
    /// Задержка печатной машинки. Отмена токена тихая: при отмене возвращается 0
    /// (задержки отключаются, остаток текста рендерится мгновенно),
    /// <see cref="OperationCanceledException"/> наружу не выходит.
    /// </summary>
    public static async Task<int> DelayAsync(int msPerChar, CancellationToken ct)
    {
        if (msPerChar <= 0)
        {
            return 0;
        }

        try
        {
            await Task.Delay(msPerChar, ct);
            return msPerChar;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
    }
}
