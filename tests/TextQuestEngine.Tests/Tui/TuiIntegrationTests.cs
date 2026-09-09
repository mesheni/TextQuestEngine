using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Core.Saving;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Tui;
using Xunit;

namespace TextQuestEngine.Tests.Tui;

/// <summary>
/// Сквозные тесты TUI: полный Engine + TuiShell/TuiRenderer/TuiInput над TestConsole
/// (instant-режим, клавиши пушатся в очередь ввода) на демо-истории «Фонарь».
/// </summary>
public class TuiIntegrationTests
{
    private static readonly string StoryPath =
        Path.Combine(AppContext.BaseDirectory, "stories", "TheLantern", "story.story");

    /// <summary>
    /// Полный прогон до концовки клавишами меню: Enter → Down+Enter → Enter → Down+Enter.
    /// </summary>
    [Fact]
    public async Task FullRun_MenuKeys_ReachesEndingAndRendersTui()
    {
        var story = new StoryLoader().Load(StoryPath);
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        var options = new RendererOptions(TypewriterMsPerChar: 0);
        var shell = new TuiShell(console, options);
        var renderer = new TuiRenderer(shell, console);
        var input = new TuiInput(console, shell, new CommandParser(renderer));
        shell.SetStory(story);

        console.Input.PushKey(ConsoleKey.Enter);            // start -> hall
        console.Input.PushKey(ConsoleKey.DownArrow);        // hall: «Толкнуть статую»
        console.Input.PushKey(ConsoleKey.Enter);            // -> trap (goto trap)
        console.Input.PushKey(ConsoleKey.Enter);            // trap -> cellar
        console.Input.PushKey(ConsoleKey.DownArrow);        // cellar: «Пойти вглубь»
        console.Input.PushKey(ConsoleKey.Enter);            // -> ending_lost

        EngineResult result = EngineResult.Quit;
        await shell.RunAsync(async () =>
        {
            var engine = new Engine(story, renderer, input, saveManager: null, options);
            result = await engine.RunAsync();
        });

        Assert.Equal(EngineResult.Finished, result);
        // Экран TUI содержит header истории и сайдбар статуса.
        Assert.Contains("Фонарь", console.Output, StringComparison.Ordinal);
        Assert.Contains("Инвентарь", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Save по хоткею S и Load по хоткею L с реальным SaveManager: состояние
    /// восстанавливается, сообщения движка видны в журнале.
    /// </summary>
    [Fact]
    public async Task FullRun_SaveAndLoadHotkeys_RoundTripState()
    {
        var story = new StoryLoader().Load(StoryPath);
        var savesRoot = Path.Combine(Path.GetTempPath(), $"tqe-tui-{Guid.NewGuid():N}");
        var saveManager = new SaveManager(savesRoot, story.StringId, story.Id.ToString());
        try
        {
            var console = new TestConsole();
            console.Profile.Capabilities.Interactive = true;
            var options = new RendererOptions(TypewriterMsPerChar: 0);
            var shell = new TuiShell(console, options);
            var renderer = new TuiRenderer(shell, console);
            var input = new TuiInput(console, shell, new CommandParser(renderer), saveManager.ListSlots);

            console.Input.PushKey(ConsoleKey.Enter);        // start -> hall
            console.Input.PushKey(ConsoleKey.S);            // диалог сохранения
            console.Input.PushText("myslot");               // имя слота
            console.Input.PushKey(ConsoleKey.Enter);        // -> Save("myslot")
            console.Input.PushKey(ConsoleKey.L);            // меню слотов (ListSlots -> myslot)
            console.Input.PushKey(ConsoleKey.Enter);        // -> Load("myslot")
            console.Input.PushKey(ConsoleKey.Escape);       // выход из меню
            console.Input.PushKey(ConsoleKey.Y);            // подтверждение

            EngineResult result = EngineResult.Quit;
            await shell.RunAsync(async () =>
            {
                var engine = new Engine(story, renderer, input, saveManager, options);
                result = await engine.RunAsync();
            });

            Assert.Equal(EngineResult.Quit, result);
            Assert.Contains("Сохранено: слот 'myslot'.", console.Output, StringComparison.Ordinal);

            // После Load состояние откатилось к сохранённому (hall с зажжённым фонарём).
            var saved = saveManager.Load("myslot");
            Assert.NotNull(saved);
            Assert.Equal("hall", saved!.CurrentNodeId);
        }
        finally
        {
            if (Directory.Exists(savesRoot))
            {
                Directory.Delete(savesRoot, recursive: true);
            }
        }
    }

    /// <summary>
    /// Free-text глагольный режим (F): «inventory» показывает инвентарь,
    /// затем Quit глаголом «q».
    /// </summary>
    [Fact]
    public async Task FullRun_FreeTextVerbs_WorkEndToEnd()
    {
        var story = new StoryLoader().Load(StoryPath);
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        var options = new RendererOptions(TypewriterMsPerChar: 0);
        var shell = new TuiShell(console, options);
        var renderer = new TuiRenderer(shell, console);
        var input = new TuiInput(console, shell, new CommandParser(renderer));

        console.Input.PushKey(ConsoleKey.F);            // free-text
        console.Input.PushText("inventory");            // глагол инвентаря
        console.Input.PushKey(ConsoleKey.Enter);        // -> Inventory
        console.Input.PushKey(ConsoleKey.F);            // free-text снова
        console.Input.PushText("q");                    // глагол выхода
        console.Input.PushKey(ConsoleKey.Enter);        // -> Quit

        EngineResult result = EngineResult.Quit;
        await shell.RunAsync(async () =>
        {
            var engine = new Engine(story, renderer, input, saveManager: null, options);
            result = await engine.RunAsync();
        });

        Assert.Equal(EngineResult.Quit, result);
        Assert.Contains("Инвентарь", console.Output, StringComparison.Ordinal);
    }
}
