using Spectre.Console.Testing;
using TextQuestEngine.Core;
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
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Настройки» (новый пункт перед «Выходом»)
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

    /// <summary>Пункт «Настройки» в списке сценариев возвращает MainMenuChoice.Settings.</summary>
    [Fact]
    public void Show_SettingsOption_ReturnsSettingsChoice()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Настройки» (перед «Выход»)
        console.Input.PushKey(ConsoleKey.Enter);

        var choice = menu.Show([Entry("Фонарь")], _ => NoSlots);

        Assert.IsType<MainMenuChoice.Settings>(choice);
    }

    /// <summary>Экран настроек: переключение печатной машинки вкл/выкл, «Назад» возвращает накопленное.</summary>
    [Fact]
    public void ShowSettings_ToggleTypewriterThenBack_ReturnsUpdatedSettings()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.Enter);      // переключить машинку (вкл -> выкл)
        console.Input.PushKey(ConsoleKey.DownArrow);  // ┐
        console.Input.PushKey(ConsoleKey.DownArrow);  // │ до «Назада»
        console.Input.PushKey(ConsoleKey.DownArrow);  // │ (7 опций + Назад)
        console.Input.PushKey(ConsoleKey.DownArrow);  // │
        console.Input.PushKey(ConsoleKey.DownArrow);  // │
        console.Input.PushKey(ConsoleKey.DownArrow);  // ┘
        console.Input.PushKey(ConsoleKey.Enter);

        var updated = menu.ShowSettings(new EngineSettings(TypewriterMsPerChar: 12));

        Assert.Equal(0, updated.TypewriterMsPerChar);
        Assert.Contains("Печатная машинка", console.Output, StringComparison.Ordinal);
    }

    /// <summary>Скорость печатной машинки циклится по пресетам; стиль рамки — по стилям.
    /// После каждого изменения курсор сбрасывается на первый пункт.</summary>
    [Fact]
    public void ShowSettings_CycleSpeedAndBorder_AppliesSequentialChanges()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Скорость»
        console.Input.PushKey(ConsoleKey.Enter);      // 12 -> 6
        console.Input.PushKey(ConsoleKey.DownArrow);  // снова «Скорость» (курсор сброшен)
        console.Input.PushKey(ConsoleKey.Enter);      // 6 -> 3
        console.Input.PushKey(ConsoleKey.DownArrow);  // «Стиль рамки»
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);      // скруглённая -> двойная
        console.Input.PushKey(ConsoleKey.DownArrow);  // ┐
        console.Input.PushKey(ConsoleKey.DownArrow);  // │ до «Назада»
        console.Input.PushKey(ConsoleKey.DownArrow);  // │ (7 опций + Назад)
        console.Input.PushKey(ConsoleKey.DownArrow);  // │
        console.Input.PushKey(ConsoleKey.DownArrow);  // │
        console.Input.PushKey(ConsoleKey.DownArrow);  // ┘
        console.Input.PushKey(ConsoleKey.Enter);

        var updated = menu.ShowSettings(new EngineSettings(TypewriterMsPerChar: 12));

        Assert.Equal(3, updated.TypewriterMsPerChar);
        Assert.Equal(TextQuestEngine.Core.PanelBorderStyle.Double, updated.PanelBorderStyle);
    }

    /// <summary>Escape на экране настроек — выход без изменений.</summary>
    [Fact]
    public void ShowSettings_Escape_ReturnsOriginalSettings()
    {
        var (menu, console) = CreateMenu();
        console.Input.PushKey(ConsoleKey.Escape);

        var original = new EngineSettings(TypewriterMsPerChar: 20);
        var updated = menu.ShowSettings(original);

        Assert.Equal(original, updated);
    }

    /// <summary>Аудио-опция: переключение «вкл → выкл → вкл», громкости не трогаются.</summary>
    [Fact]
    public void ShowSettings_AudioToggle_TogglesAndReturns()
    {
        var (menu, console) = CreateMenu();
        // Опции: [Машинка, Скорость, Стиль, Звук, Музыка, Звуки, Назад].
        console.Input.PushKey(ConsoleKey.DownArrow);  // ┐
        console.Input.PushKey(ConsoleKey.DownArrow);  // │ «Звук»
        console.Input.PushKey(ConsoleKey.DownArrow);  // ┘
        console.Input.PushKey(ConsoleKey.Enter);      // вкл -> выкл
        // Курсор сбросился на первый пункт — снова три Down до «Звука».
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);      // выкл -> вкл
        console.Input.PushKey(ConsoleKey.Escape);

        var updated = menu.ShowSettings(new EngineSettings(MusicVolume: 55));

        Assert.True(updated.AudioEnabled);
        Assert.Equal(55, updated.MusicVolume);
        Assert.Contains("Звук", console.Output, StringComparison.Ordinal);
    }

    /// <summary>Цикл громкости музыки: 100% -> 0% -> 10% (через повторный вход в настройки).</summary>
    [Fact]
    public void ShowSettings_MusicVolumeCycles_WrapsToZero()
    {
        var (menu, console) = CreateMenu();
        // [Машинка, Скорость, Стиль, Звук, Музыка, ...]: 4 Down до «Музыка».
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);      // 100 -> 0
        // Курсор сброшен: 4 Down снова до «Музыка».
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);      // 0 -> 10
        console.Input.PushKey(ConsoleKey.Escape);

        var updated = menu.ShowSettings(new EngineSettings(MusicVolume: 100));

        Assert.Equal(10, updated.MusicVolume);
    }
}
