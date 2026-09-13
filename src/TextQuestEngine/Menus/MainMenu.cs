using Spectre.Console;
using TextQuestEngine.Core;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Menus;

/// <summary>Выбор игрока в главном меню.</summary>
public abstract record MainMenuChoice
{
    /// <summary>Выйти из программы.</summary>
    public sealed record Exit : MainMenuChoice;

    /// <summary>Запустить сценарий.</summary>
    /// <param name="Story">Выбранный сценарий.</param>
    /// <param name="SlotToLoad">Слот «Продолжить» (сохранение этого же сценария), либо <c>null</c> — новая игра.</param>
    public sealed record Play(StoryEntry Story, string? SlotToLoad) : MainMenuChoice;

    /// <summary>Открыть настройки движка.</summary>
    public sealed record Settings : MainMenuChoice;
}

/// <summary>Главное меню: список сценариев → «Новая игра / Продолжить / Назад».</summary>
public interface IMainMenu
{
    /// <summary>Показывает меню и ждёт выбор игрока.</summary>
    /// <param name="stories">Доступные сценарии.</param>
    /// <param name="listSlots">Слоты сохранений конкретного сценария (привязка сохранений к сценариям).</param>
    MainMenuChoice Show(IReadOnlyList<StoryEntry> stories, Func<StoryDocument, IReadOnlyList<string>> listSlots);

    /// <summary>Показывает экран настроек; возвращает обновлённые настройки (сохраняет вызывающий).</summary>
    EngineSettings ShowSettings(EngineSettings settings);
}

/// <summary>
/// Главное меню на <see cref="SelectionPrompt{T}"/>. Допустимо только ВНЕ Live-региона TUI
/// (промпты Spectre несовместимы с активным Live — см. TuiShell), поэтому меню показывается
/// до запуска игровой сессии. Escape на верхнем уровне = выход, в подменю = «Назад».
/// </summary>
public sealed class MainMenu : IMainMenu
{
    private const string NewGameLabel = "Новая игра";
    private const string ContinueLabel = "Загрузить сохранение…";
    private const string BackLabel = "Назад";

    private readonly IAnsiConsole _console;

    /// <summary>Создаёт меню над консолью Spectre (в тестах — <c>TestConsole</c>).</summary>
    public MainMenu(IAnsiConsole console)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
    }

    /// <inheritdoc/>
    public MainMenuChoice Show(IReadOnlyList<StoryEntry> stories, Func<StoryDocument, IReadOnlyList<string>> listSlots)
    {
        ArgumentNullException.ThrowIfNull(stories);
        ArgumentNullException.ThrowIfNull(listSlots);

        while (true)
        {
            // Количество слотов считаем один раз на показ: конвертер SelectionPrompt
            // вызывается на каждый рендер, а ListSlots ходит по диску. Ключ — вся запись
            // (включая путь), а не StoryDocument: две папки с одинаковым содержимым
            // story.json не должны коллизировать.
            var slotCounts = stories.ToDictionary(
                entry => entry,
                entry => listSlots(entry.Story).Count);

            var prompt = new SelectionPrompt<StoryOption>()
                .Title("[bold yellow]Выберите сценарий[/]")
                .PageSize(12);
            prompt.UseConverter(option => option switch
            {
                _ when option.IsExit => "[red]Выход[/]",
                _ when option.IsSettings => "[grey]Настройки[/]",
                _ => FormatStory(option.Entry!, slotCounts[option.Entry!]),
            });
            prompt.AddChoices(stories.Select(story => new StoryOption(story)));
            prompt.AddChoices(new StoryOption(null, IsSettings: true));
            prompt.AddChoices(new StoryOption(null));
            prompt.CancelResult = () => null!;

            var selected = _console.Prompt(prompt);
            if (selected is null || selected.IsExit)
            {
                return new MainMenuChoice.Exit();
            }

            if (selected.IsSettings)
            {
                return new MainMenuChoice.Settings();
            }

            var play = ShowScenarioMenu(selected.Entry!, listSlots);
            if (play is not null)
            {
                return play;
            }

            // «Назад» из подменю сценария — снова список сценариев.
        }
    }

    /// <inheritdoc/>
    public EngineSettings ShowSettings(EngineSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var current = settings;
        while (true)
        {
            var prompt = new SelectionPrompt<SettingsOption>()
                .Title("[bold yellow]Настройки[/]")
                .PageSize(10);
            prompt.UseConverter(option => option.IsBack ? BackLabel : option.Describe(current));
            prompt.AddChoices(
                new SettingsOption(
                    s => $"Печатная машинка: {(s.TypewriterMsPerChar > 0 ? "вкл" : "[red]выкл[/]")}",
                    s => s with { TypewriterMsPerChar = s.TypewriterMsPerChar > 0 ? 0 : 12 }),
                new SettingsOption(
                    s => $"Скорость печатной машинки: {DescribeSpeed(s.TypewriterMsPerChar)}",
                    s => s with { TypewriterMsPerChar = CycleTypewriterSpeed(s.TypewriterMsPerChar) }),
                new SettingsOption(
                    s => $"Стиль рамки: {DescribeBorder(s.PanelBorderStyle)}",
                    s => s with { PanelBorderStyle = NextBorder(s.PanelBorderStyle) }),
                new SettingsOption(
                    s => $"Звук: {(s.AudioEnabled ? "вкл" : "[red]выкл[/]")}",
                    s => s with { AudioEnabled = !s.AudioEnabled }),
                new SettingsOption(
                    s => $"Громкость музыки: {s.MusicVolume}%",
                    s => s with { MusicVolume = CycleVolume(s.MusicVolume) }),
                new SettingsOption(
                    s => $"Громкость звуков: {s.SoundVolume}%",
                    s => s with { SoundVolume = CycleVolume(s.SoundVolume) }),
                new SettingsOption());
            prompt.CancelResult = () => null!;

            var selected = _console.Prompt(prompt);
            if (selected is null || selected.IsBack)
            {
                return current;
            }

            current = selected.Apply(current);
            // Цикл: изменение применяется сразу, «Назад» возвращает накопленный результат.
        }
    }

    private static string DescribeSpeed(int msPerChar)
        => msPerChar <= 0 ? "[grey]— (машинка выключена)[/]" : $"{msPerChar} мс/символ";

    /// <summary>Цикл пресетов скорости: 12 → 6 → 3 → 20 → 12; выключенная машинка включается на 12.</summary>
    private static int CycleTypewriterSpeed(int current)
        => current switch
        {
            <= 0 => 12,
            >= 20 => 12,
            >= 12 => 6,
            >= 6 => 3,
            _ => 20,
        };

    /// <summary>Цикл громкости: +10%, после 100% — в 0.</summary>
    private static int CycleVolume(int current) => current >= 100 ? 0 : current + 10;

    private static string DescribeBorder(PanelBorderStyle border) => border switch
    {
        PanelBorderStyle.Rounded => "скруглённая",
        PanelBorderStyle.Double => "двойная",
        PanelBorderStyle.Single => "одинарная",
        PanelBorderStyle.Heavy => "жирная",
        PanelBorderStyle.None => "нет",
        _ => "скруглённая",
    };

    private static PanelBorderStyle NextBorder(PanelBorderStyle border) => border switch
    {
        PanelBorderStyle.Rounded => PanelBorderStyle.Double,
        PanelBorderStyle.Double => PanelBorderStyle.Single,
        PanelBorderStyle.Single => PanelBorderStyle.Heavy,
        PanelBorderStyle.Heavy => PanelBorderStyle.None,
        _ => PanelBorderStyle.Rounded,
    };

    /// <summary>Опция экрана настроек: подпись от текущих настроек + применяемое изменение.</summary>
    private sealed record SettingsOption(
        Func<EngineSettings, string>? Describe,
        Func<EngineSettings, EngineSettings> Apply)
    {
        public bool IsBack => Describe is null;

        /// <summary>Опция «Назад».</summary>
        public SettingsOption()
            : this(null, s => s)
        {
        }
    }

    private MainMenuChoice? ShowScenarioMenu(StoryEntry entry, Func<StoryDocument, IReadOnlyList<string>> listSlots)
    {
        var slots = listSlots(entry.Story);

        while (true)
        {
            var prompt = new SelectionPrompt<string>()
                .Title($"[bold yellow]{MarkupSanitizer.Escape(entry.Story.Title)}[/]")
                .PageSize(12);
            prompt.AddChoices(NewGameLabel);
            if (slots.Count > 0)
            {
                prompt.AddChoices(ContinueLabel);
            }

            prompt.AddChoices(BackLabel);
            prompt.CancelResult = () => null!;

            var selected = _console.Prompt(prompt);
            if (selected is null || selected == BackLabel)
            {
                return null;
            }

            if (selected == NewGameLabel)
            {
                return new MainMenuChoice.Play(entry, SlotToLoad: null);
            }

            var slot = ShowSlotMenu(slots);
            if (slot is not null)
            {
                return new MainMenuChoice.Play(entry, slot);
            }

            // «Назад» из списка слотов — снова подменю сценария.
        }
    }

    private string? ShowSlotMenu(IReadOnlyList<string> slots)
    {
        var prompt = new SelectionPrompt<SlotOption>()
            .Title("[bold yellow]Сохранение[/]")
            .PageSize(12);
        // Слот теоретически может называться «Назад» — поэтому опции обёрнуты в record,
        // а коллизия строк невозможна.
        prompt.UseConverter(option => option.IsBack ? BackLabel : option.Slot!);
        prompt.AddChoices(slots.Select(slot => new SlotOption(slot)));
        prompt.AddChoices(new SlotOption(null));
        prompt.CancelResult = () => null!;

        var selected = _console.Prompt(prompt);
        return selected is null || selected.IsBack ? null : selected.Slot;
    }

    private static string FormatStory(StoryEntry entry, int slotCount)
    {
        var title = MarkupSanitizer.Escape(entry.Story.Title);
        var author = string.IsNullOrWhiteSpace(entry.Story.Author)
            ? string.Empty
            : $" [grey]— {MarkupSanitizer.Escape(entry.Story.Author)}[/]";
        var saves = slotCount > 0 ? $" [grey]({slotCount} {PluralizeSlots(slotCount)})[/]" : string.Empty;
        return title + author + saves;
    }

    private static string PluralizeSlots(int count)
        => (count % 10, count % 100) switch
        {
            (1, not 11) => "сохранение",
            (2 or 3 or 4, not 12 and not 13 and not 14) => "сохранения",
            _ => "сохранений",
        };

    /// <summary>Опция списка сценариев; <c>null</c> в <see cref="Entry"/> — «Выход»,
    /// либо пункт «Настройки» (без сценария).</summary>
    private sealed record StoryOption(StoryEntry? Entry, bool IsSettings = false)
    {
        public bool IsExit => Entry is null && !IsSettings;
    }

    /// <summary>Опция списка слотов; <c>null</c> в <see cref="Slot"/> — «Назад».</summary>
    private sealed record SlotOption(string? Slot)
    {
        public bool IsBack => Slot is null;
    }
}
