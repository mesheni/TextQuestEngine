using System.Text;
using Spectre.Console;
using TextQuestEngine;
using TextQuestEngine.Core;
using TextQuestEngine.Menus;

// Кириллица и «—» в телах узлов требуют UTF-8: на legacy-консолях (CP866/CP437) без этого — «?».
TryEnableUtf8();

var cli = CliOptions.Parse(
    args,
    Path.Combine(AppContext.BaseDirectory, "stories/.saves"));

if (cli.Help)
{
    PrintUsage();
    return 0;
}

var settingsPath = cli.SettingsPath ?? Path.Combine(AppContext.BaseDirectory, "settings.json");
var app = new GameApp(
    AnsiConsole.Console,
    cli,
    Path.Combine(AppContext.BaseDirectory, "stories"),
    new MainMenu(AnsiConsole.Console),
    new JsonSettingsStore(settingsPath));

return await app.RunAsync();

static void TryEnableUtf8()
{
    try
    {
        if (!Console.IsOutputRedirected)
        {
            Console.OutputEncoding = Encoding.UTF8;
        }

        if (!Console.IsInputRedirected)
        {
            Console.InputEncoding = Encoding.UTF8;
        }
    }
    catch (Exception ex) when (ex is IOException or PlatformNotSupportedException)
    {
        // Некоторые хосты запрещают смену кодировки — остаёмся на текущей.
    }
}

static void PrintUsage()
{
    AnsiConsole.MarkupLine("[bold]TextQuestEngine[/] — движок текстовых квестов");
    AnsiConsole.MarkupLine("Использование: TextQuestEngine [grey][[--story <path>]] [[--saves-dir <path>]] [[--settings <path>]] [[--no-typewriter]] [[--plain]][/]");
    AnsiConsole.MarkupLine("Без --story открывается меню сценариев; после каждой истории — возврат в меню.");
    AnsiConsole.MarkupLine("  [bold]--story <path>[/]        прямой запуск конкретной истории (.story или story.json), без меню");
    AnsiConsole.MarkupLine("  [bold]--saves-dir <path>[/]    корень сохранений (по умолчанию — stories/.saves в build-выводе)");
    AnsiConsole.MarkupLine("  [bold]--settings <path>[/]     путь к settings.json (по умолчанию — settings.json в build-выводе)");
    AnsiConsole.MarkupLine("  [bold]--no-typewriter[/]       отключить эффект печатной машинки (только этот запуск; настройки в меню)");
    AnsiConsole.MarkupLine("  [bold]--no-audio[/]            отключить звук и музыку (только этот запуск; настройки в меню)");
    AnsiConsole.MarkupLine("  [bold]--plain[/]               потоковый режим вместо полноэкранного TUI");
}
