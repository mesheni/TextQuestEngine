namespace TextQuestEngine;

/// <summary>
/// Разобранные аргументы командной строки. Поддерживаются: <c>--story &lt;path&gt;</c>,
/// <c>--saves-dir &lt;path&gt;</c>, флаги <c>--no-typewriter</c>, <c>--plain</c>, <c>--help</c>.
/// Все имена регистронезависимы (единая конвенция — раньше --story был case-sensitive,
/// а --no-typewriter нет).
/// </summary>
public sealed record CliOptions(
    string StoryPath,
    string SavesDir,
    bool NoTypewriter = false,
    bool Plain = false,
    bool Help = false)
{
    /// <summary>Разбирает аргументы; дефолты передаются снаружи для тестируемости.</summary>
    /// <param name="args">Аргументы процесса.</param>
    /// <param name="defaultStoryPath">Путь истории по умолчанию (build-вывод).</param>
    /// <param name="defaultSavesDir">Корень сохранений по умолчанию (build-вывод).</param>
    public static CliOptions Parse(string[] args, string defaultStoryPath, string defaultSavesDir)
    {
        ArgumentNullException.ThrowIfNull(args);

        var storyPath = defaultStoryPath;
        var savesDir = defaultSavesDir;
        var noTypewriter = false;
        var plain = false;
        var help = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--story":
                    if (TryTakeValue(args, ref i, out var storyValue))
                    {
                        storyPath = storyValue;
                    }
                    else
                    {
                        WarnMissingValue("--story");
                    }

                    break;

                case "--saves-dir":
                    if (TryTakeValue(args, ref i, out var savesValue))
                    {
                        savesDir = savesValue;
                    }
                    else
                    {
                        WarnMissingValue("--saves-dir");
                    }

                    break;

                case "--no-typewriter":
                    noTypewriter = true;
                    break;

                case "--plain":
                    plain = true;
                    break;

                case "--help" or "-h" or "/?":
                    help = true;
                    break;

                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal))
                    {
                        Console.Error.WriteLine($"Неизвестный аргумент: {args[i]} (см. --help)");
                    }

                    break;
            }
        }

        return new CliOptions(storyPath, savesDir, noTypewriter, plain, help);
    }

    private static bool TryTakeValue(string[] args, ref int index, out string value)
    {
        if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            index++;
            value = args[index];
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static void WarnMissingValue(string option)
        => Console.Error.WriteLine($"Аргумент {option} требует значение; использовано значение по умолчанию.");
}
