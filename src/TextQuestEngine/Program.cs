using System.Text;
using System.Text.Json;
using Spectre.Console;
using TextQuestEngine;
using TextQuestEngine.Core;
using TextQuestEngine.Core.Saving;
using TextQuestEngine.Input;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;
using TextQuestEngine.Tui;

// Кириллица и «—» в телах узлов требуют UTF-8: на legacy-консолях (CP866/CP437) без этого — «?».
TryEnableUtf8();

var cli = CliOptions.Parse(
    args,
    Path.Combine(AppContext.BaseDirectory, "stories/TheLantern/story.json"),
    Path.Combine(AppContext.BaseDirectory, "stories/.saves"));

if (cli.Help)
{
    PrintUsage();
    return 0;
}

StoryDocument story;
try
{
    story = new StoryLoader().Load(cli.StoryPath);
}
catch (FileNotFoundException)
{
    AnsiConsole.MarkupLine($"[red]История не найдена:[/] {MarkupSanitizer.Escape(cli.StoryPath)}");
    return 1;
}
catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
{
    // ArgumentException: null label выбора проходит STJ-десериализацию и падает в guard'е модели.
    AnsiConsole.MarkupLine($"[red]Не удалось загрузить историю:[/] {MarkupSanitizer.Escape(ex.Message)}");
    return 1;
}

var validation = new StoryValidator().Validate(story);
foreach (var error in validation.Errors)
{
    var color = error.Level == ValidationErrorLevel.Error ? "red" : "yellow";
    AnsiConsole.MarkupLine($"[{color}]{error.Level}:[/] {MarkupSanitizer.Escape(error.Message)}");
}

if (validation.HasErrors)
{
    return 1;
}

var options = new RendererOptions(TypewriterMsPerChar: cli.NoTypewriter ? 0 : 12);
var console = AnsiConsole.Console;
var saveManager = new SaveManager(cli.SavesDir, story.Id.ToString());

EngineResult result;
try
{
    if (cli.Plain)
    {
        // Потоковый фолбэк (неинтерактивные консоли): скроллящийся вывод + меню SelectionPrompt.
        var renderer = new SpectreConsoleRenderer(console, options);
        var input = new ConsoleInput(console, options);
        var engine = new Engine(story, renderer, input, saveManager, options);

        await renderer.FigletTitleAsync(story.Title, default);
        result = await engine.RunAsync();
    }
    else
    {
        // Полноэкранный TUI: сплэш до Live-цикла, затем движок внутри раскладки.
        var shell = new TuiShell(console, options);
        var renderer = new TuiRenderer(shell, console);
        var parser = new CommandParser(renderer);
        var input = new TuiInput(console, shell, parser, saveManager.ListSlots);
        var engine = new Engine(story, renderer, input, saveManager, options);

        await renderer.FigletTitleAsync(story.Title, default);
        console.Write(new Markup(
            string.IsNullOrWhiteSpace(story.Author)
                ? "[grey]Любая клавиша — начать[/]"
                : $"[grey]{MarkupSanitizer.Escape(story.Author)} · любая клавиша — начать[/]"));
        _ = console.Input.ReadKey(intercept: true);

        shell.SetStory(story);
        result = EngineResult.Quit;
        await shell.RunAsync(() => engine.RunAsync());
    }
}
catch (InvalidOperationException ex) when (ex.Message.Contains("non-interactive", StringComparison.Ordinal))
{
    // Spectre бросает это при перенаправленном stdin/stdout: подсказываем фолбэк.
    AnsiConsole.MarkupLine("[red]Требуется интерактивный терминал.[/] Для перенаправлённого ввода/вывода запустите с [bold]--plain[/].");
    return 1;
}
catch (IOException)
{
    // «Неверный дескриптор» из ConsolePal при недоступной консоли (headless-запуск).
    var hint = cli.Plain ? string.Empty : " Для перенаправлённого ввода/вывода запустите с [bold]--plain[/].";
    AnsiConsole.MarkupLine($"[red]Ввод недоступен: требуется интерактивный терминал.[/]{hint}");
    return 1;
}
catch (Exception ex)
{
    // Последняя линия обороны: любое непредвиденное — внятное сообщение вместо стектрейса.
    AnsiConsole.MarkupLine($"[red]Ошибка исполнения:[/] {MarkupSanitizer.Escape(ex.Message)}");
    return 1;
}

AnsiConsole.MarkupLine(result switch
{
    EngineResult.Finished => "[green]История завершена.[/]",
    EngineResult.Quit => "[yellow]Выход из игры.[/]",
    _ => "[red]Ошибка исполнения.[/]",
});

return result == EngineResult.Error ? 1 : 0;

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
    AnsiConsole.MarkupLine("Использование: TextQuestEngine [grey][[--story <path>]] [[--saves-dir <path>]] [[--no-typewriter]] [[--plain]][/]");
    AnsiConsole.MarkupLine("  [bold]--story <path>[/]      путь к story.json (по умолчанию — демо-квест «Фонарь» из build-вывода)");
    AnsiConsole.MarkupLine("  [bold]--saves-dir <path>[/]  корень сохранений (по умолчанию — stories/.saves в build-выводе)");
    AnsiConsole.MarkupLine("  [bold]--no-typewriter[/]     отключить эффект печатной машинки");
    AnsiConsole.MarkupLine("  [bold]--plain[/]             потоковый режим вместо полноэкранного TUI");
}
