using Spectre.Console;

namespace TextQuestEngine.Rendering;

/// <summary>
/// Блокирующее ожидание клавиши «продолжить» (Enter/Space/Esc), прочие клавиши игнорируются.
/// Исключение ввода (очередь TestConsole исчерпана, stdin перенаправлен/недоступен) трактуется
/// как «продолжить сразу» — headless-прогоны тестов не зависают.
/// </summary>
internal static class ContinueKey
{
    public static void Wait(IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);

        while (true)
        {
            ConsoleKeyInfo? key;
            try
            {
                key = console.Input.ReadKey(intercept: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or PlatformNotSupportedException)
            {
                return;
            }

            if (key is null || key.Value.Key is ConsoleKey.Enter or ConsoleKey.Spacebar or ConsoleKey.Escape)
            {
                return;
            }
        }
    }
}
