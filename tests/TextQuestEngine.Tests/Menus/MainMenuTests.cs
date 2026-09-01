using Spectre.Console.Testing;
using TextQuestEngine.Menus;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Menus;

/// <summary>
/// Тесты MainMenu на TestConsole: выбор сценария → «Новая игра»/«Продолжить»/«Назад»,
/// Escape = выход/назад. Ввод — только клавиши (TestConsole не пушит не-ASCII текст).
/// </summary>
public class MainMenuTests
{
    private static readonly IReadOnlyList<string> NoSlots = [];

    private static StoryEntry Entry(string title)
        => new(
            new StoryDocument(
                Id: Guid.NewGuid(),
                Title: title,
                Author: "Автор",
                StartNodeId: "start",
                Nodes: new Dictionary<string, Node>(),
                StringId: title),
            $"stories/{title}/story.json");

    private static (MainMenu Menu, TestConsole Console) CreateMenu()
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Interactive = true;
        return (new MainMenu(console), console);
    }

    /// <summary>Сценарий → «Новая игра»: Play без слота.</summary>
    [Fact]
    public void Show_EnterStoryThenNewGame_ReturnsPlayWithoutSlot()
    {
        var (menu, console) = CreateMenu();
        var entry = Entry("Фонарь");
        console.Input.PushKey(ConsoleKey.Enter); // выбрать первый сценарий
        console.Input.PushKey(ConsoleKey.Enter); // «Новая игра» (первый пункт подменю)

        var choice = menu.Show([entry], _ => NoSlots);

        var play = Assert.IsType<MainMenuChoice.Play>(choice);
        Assert.Same(entry, play.Story);
        Assert.Null(play.SlotToLoad);
        Assert.Contains("Выберите сценарий", console.Output, StringComparison.Ordinal);
        Assert.Contains("Новая игра", console.Output, StringComparison.Ordinal);
    }

    /// <summary>Сценарий → «Загрузить сохранение…» → слот: Play со слотом этого сценария.</summary>
    [Fact]
    public void Show_ContinueWithSlot_ReturnsPlayWithSlot()
    {
        var (menu, console) = CreateMenu();
        var entry = Entry("Фонарь");
        console.Input.PushKey(ConsoleKey.Enter);      // выбрать сценарий
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Загрузить сохранение…»
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.Enter);      // первый слот — autosave

        var choice = menu.Show([entry], _ => (IReadOnlyList<string>)["autosave", "slot1"]);

        var play = Assert.IsType<MainMenuChoice.Play>(choice);
        Assert.Same(entry, play.Story);
        Assert.Equal("autosave", play.SlotToLoad);
        Assert.Contains("2 сохранения", console.Output, StringComparison.Ordinal);
    }

    /// <summary>Escape в списке сценариев = выход из программы.</summary>
    [Fact]
    public void Show_EscapeAtStoryList_ReturnsExit()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.Escape);

        var choice = menu.Show([Entry("Фонарь")], _ => NoSlots);

        Assert.IsType<MainMenuChoice.Exit>(choice);
    }

    /// <summary>«Назад» в подменю сценария возвращает к списку сценариев; «Выход» завершает.</summary>
    [Fact]
    public void Show_BackFromScenarioMenuThenExit_ReturnsExit()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.Enter);      // выбрать сценарий
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Назад» (подменю без сохранений: 2 пункта)
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Выход» в списке сценариев
        console.Input.PushKey(ConsoleKey.Enter);

        var choice = menu.Show([Entry("Фонарь")], _ => NoSlots);

        Assert.IsType<MainMenuChoice.Exit>(choice);
    }

    /// <summary>Без сохранений пункт «Загрузить сохранение…» не показывается.</summary>
    [Fact]
    public void Show_NoSlots_HidesContinueOption()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.Enter); // сценарий
        console.Input.PushKey(ConsoleKey.Enter); // «Новая игра» — единственный осмысленный пункт

        _ = menu.Show([Entry("Фонарь")], _ => NoSlots);

        Assert.DoesNotContain("Загрузить сохранение", console.Output, StringComparison.Ordinal);
    }

    /// <summary>«Назад» из списка слотов возвращает в подменю сценария, затем новая игра.</summary>
    [Fact]
    public void Show_BackFromSlotMenu_ReturnsToScenarioMenu()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.Enter);      // сценарий
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Загрузить сохранение…»
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Назад» (в списке слотов)
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.Enter);      // «Новая игра»

        var choice = menu.Show([Entry("Фонарь")], _ => (IReadOnlyList<string>)["autosave"]);

        var play = Assert.IsType<MainMenuChoice.Play>(choice);
        Assert.Null(play.SlotToLoad);
    }
}
