using System.Text.Json;
using Spectre.Console;
using TextQuestEngine.Core;
using TextQuestEngine.Core.Saving;
using TextQuestEngine.Input;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;

const string DefaultStory = "stories/TheLantern/story.json";
const string DefaultSavesDir = "stories/.saves";

var storyPath = GetArgument("--story", Path.Combine(AppContext.BaseDirectory, DefaultStory));
var savesDir = GetArgument("--saves-dir", Path.Combine(AppContext.BaseDirectory, DefaultSavesDir));
var noTypewriter = args.Contains("--no-typewriter", StringComparer.OrdinalIgnoreCase);

StoryDocument story;
try
{
    story = new StoryLoader().Load(storyPath);
}
catch (FileNotFoundException)
{
    AnsiConsole.MarkupLine($"[red]История не найдена:[/] {storyPath}");
    return 1;
}
catch (Exception ex) when (ex is JsonException or InvalidOperationException)
{
    AnsiConsole.MarkupLine($"[red]Не удалось загрузить историю:[/] {ex.Message}");
    return 1;
}

var validation = new StoryValidator().Validate(story);
foreach (var error in validation.Errors)
{
    var color = error.Level == ValidationErrorLevel.Error ? "red" : "yellow";
    AnsiConsole.MarkupLine($"[{color}]{error.Level}:[/] {error.Message}");
}

if (validation.HasErrors)
{
    return 1;
}

var options = new RendererOptions(TypewriterMsPerChar: noTypewriter ? 0 : 12);
var console = AnsiConsole.Console;
var renderer = new SpectreConsoleRenderer(console, options);
var input = new ConsoleInput(console, options);
var saveManager = new SaveManager(savesDir, story.Id.ToString());
var engine = new Engine(story, renderer, input, saveManager, options);

await renderer.FigletTitleAsync(story.Title, default);
var result = await engine.RunAsync();

AnsiConsole.MarkupLine(result switch
{
    EngineResult.Finished => "[green]История завершена.[/]",
    EngineResult.Quit => "[yellow]Выход из игры.[/]",
    _ => "[red]Ошибка исполнения.[/]",
});

return result == EngineResult.Error ? 1 : 0;

string GetArgument(string name, string defaultValue)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : defaultValue;
}
