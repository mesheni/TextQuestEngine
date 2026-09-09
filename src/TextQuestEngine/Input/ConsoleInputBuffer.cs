using Spectre.Console;

namespace TextQuestEngine.Input;

/// <summary>
/// Управление буфером консольного ввода вокруг анимаций: нажатия, сделанные во время
/// эффектов (печатная машинка), не должны «проскакивать» в следующее меню выбора.
/// Все обращения к консоли — в headless-ограждениях (редирект, тест-раннер):
/// ввод недоступен — операции тихо пропускаются.
/// </summary>
public static class ConsoleInputBuffer
{
    /// <summary>
    /// Пытается вычитать одну клавишу из буфера (сигнал «пропустить анимацию»).
    /// <c>false</c> — буфер пуст или ввод недоступен.
    /// </summary>
    public static bool TryReadSkip(IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);

        try
        {
            if (!console.Input.IsKeyAvailable())
            {
                return false;
            }

            _ = console.Input.ReadKey(intercept: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or PlatformNotSupportedException)
        {
            // Headless: дескриптор консоли недоступен — пропуск не работает, анимация доигрывает.
            return false;
        }
    }

    /// <summary>Вычитывает буфер ввода до пуста (нажатия во время анимации не доходят до меню).</summary>
    public static void Drain(IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);

        try
        {
            while (console.Input.IsKeyAvailable())
            {
                _ = console.Input.ReadKey(intercept: true);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or PlatformNotSupportedException)
        {
            // Headless: буфера нет — чистить нечего.
        }
    }
}
