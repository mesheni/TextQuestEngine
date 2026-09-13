namespace TextQuestEngine;

/// <summary>
/// Разобранные аргументы командной строки. Поддерживаются: <c>--story &lt;path&gt;</c>,
/// <c>--saves-dir &lt;path&gt;</c>, <c>--settings &lt;path&gt;</c>, флаги <c>--no-typewriter</c>,
/// <c>--no-audio</c>, <c>--plain</c>, <c>--help</c>. Все имена регистронезависимы (единая конвенция — раньше
/// --story был case-sensitive, а --no-typewriter нет). Без <c>--story</c> открывается меню сценариев.
/// </summary>
public sealed record CliOptions(
    string? StoryPath,
    string SavesDir,
    bool NoTypewriter = false,
    bool NoAudio = false,
    bool Plain = false,
    bool Help = false,
    string? SettingsPath = null)
{
    /// <summary>Разбирает аргументы; дефолт сохранений передаётся снаружи для тестируемости.</summary>
    /// <param name="args">Аргументы процесса.</param>
    /// <param name="defaultSavesDir">Корень сохранений по умолчанию (build-вывод).</param>
    public static CliOptions Parse(string[] args, string defaultSavesDir)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? storyPath = null;
        var savesDir = defaultSavesDir;
        var noTypewriter = false;
        var noAudio = false;
        var plain = false;
        var help = false;
        string? settingsPath = null;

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

                case "--settings":
                    if (TryTakeValue(args, ref i, out var settingsValue))
                    {
                        settingsPath = settingsValue;
                    }
                    else
                    {
                        WarnMissingValue("--settings");
                    }

                    break;

                case "--no-typewriter":
                    noTypewriter = true;
                    break;

                case "--no-audio":
                    noAudio = true;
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

        return new CliOptions(storyPath, savesDir, noTypewriter, noAudio, plain, help, settingsPath);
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
        => Console.Error.WriteLine($"Аргумент {option} требует значение; значение проигнорировано.");
}
