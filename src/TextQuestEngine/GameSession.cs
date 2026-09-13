using Spectre.Console;
using TextQuestEngine.Audio;
using TextQuestEngine.Core;
using TextQuestEngine.Core.Saving;
using TextQuestEngine.Input;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Tui;

namespace TextQuestEngine;

/// <summary>
/// Одна игровая сессия: сборка plain/TUI-стека под конкретный сценарий и запуск движка.
/// Стек создаётся заново на каждую сессию (TuiShell владеет Live-регионом — переиспользовать
/// его между сессиями нельзя), поэтому после завершения консоль свободна для меню.
/// </summary>
public static class GameSession
{
    /// <summary>Запускает сессию сценария.</summary>
    /// <param name="console">Консоль Spectre.</param>
    /// <param name="cli">Опции командной строки (режим, typewriter, каталог сохранений).</param>
    /// <param name="story">Сценарий.</param>
    /// <param name="initialSlot">Слот «Продолжить»: до первого ввода игрока подаётся Load(слот).</param>
    /// <param name="splash">Показывать сплэш с ожиданием клавиши (прямой запуск без меню).</param>
    /// <param name="settings">Пользовательские настройки движка; CLI-флаги перекрывают их на этот запуск.</param>
    /// <param name="storyDir">Папка истории (для ассетов art/, audio/); <c>null</c> — ассеты недоступны.</param>
    public static async Task<EngineResult> RunAsync(
        IAnsiConsole console,
        CliOptions cli,
        StoryDocument story,
        string? initialSlot,
        bool splash,
        EngineSettings settings,
        string? storyDir = null)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(cli);
        ArgumentNullException.ThrowIfNull(story);
        ArgumentNullException.ThrowIfNull(settings);

        // Приоритет: CLI > настройки > дефолты. --no-typewriter действует только на этот запуск.
        var options = new RendererOptions(
            TypewriterMsPerChar: cli.NoTypewriter ? 0 : settings.TypewriterMsPerChar,
            PanelBorderStyle: settings.PanelBorderStyle);
        var saveManager = new SaveManager(cli.SavesDir, story.StringId, story.Id.ToString());

        IAssetLocator? assets = storyDir is null ? null : new StoryAssetLocator(storyDir);
        var audio = CreateAudioService(cli, settings);
        try
        {
            return await RunCoreAsync(console, cli, story, initialSlot, splash, settings, options, saveManager, audio, assets);
        }
        finally
        {
            audio.Dispose();
        }
    }

    private static async Task<EngineResult> RunCoreAsync(
        IAnsiConsole console,
        CliOptions cli,
        StoryDocument story,
        string? initialSlot,
        bool splash,
        EngineSettings settings,
        RendererOptions options,
        SaveManager saveManager,
        IAudioService audio,
        IAssetLocator? assets)
    {
        if (cli.Plain)
        {
            // Потоковый фолбэк (неинтерактивные консоли): скроллящийся вывод + меню SelectionPrompt.
            var renderer = new SpectreConsoleRenderer(console, options, assets);
            IInput input = new ConsoleInput(console, options);
            if (initialSlot is not null)
            {
                input = new PrefacedInput(input, new Load(initialSlot));
            }

            var engine = new Engine(story, renderer, input, saveManager, options, audio, assets);

            await renderer.FigletTitleAsync(story.Title, default);
            return await engine.RunAsync();
        }

        // Полноэкранный TUI: сплэш до Live-цикла, затем движок внутри раскладки.
        var shell = new TuiShell(console, options, assets);
        var renderer2 = new TuiRenderer(shell, console);
        var parser = new CommandParser(renderer2);
        IInput input2 = new TuiInput(console, shell, parser, saveManager.ListSlots);
        if (initialSlot is not null)
        {
            input2 = new PrefacedInput(input2, new Load(initialSlot));
        }

        var engine2 = new Engine(story, renderer2, input2, saveManager, options, audio, assets);

        if (splash)
        {
            await renderer2.FigletTitleAsync(story.Title, default);
            console.Write(new Markup(
                string.IsNullOrWhiteSpace(story.Author)
                    ? "[grey]Любая клавиша — начать[/]"
                    : $"[grey]{MarkupSanitizer.Escape(story.Author)} · любая клавиша — начать[/]"));
            _ = console.Input.ReadKey(intercept: true);
        }

        shell.SetStory(story);
        var result = EngineResult.Quit;

        // TuiShell.RunAsync(Func<Task>) не возвращает результат inner-делегата — захват замыканием.
        // (Раньше результат TUI-сессии терялся и всегда считался Quit.)
        await shell.RunAsync(async () => result = await engine2.RunAsync());
        return result;
    }

    /// <summary>
    /// Аудио-сервис сессии: NAudio на Windows при включённом звуке, иначе тихий no-op.
    /// Громкости настроек применяются сразу.
    /// </summary>
    private static IAudioService CreateAudioService(CliOptions cli, EngineSettings settings)
    {
        if (cli.NoAudio || !settings.AudioEnabled || !OperatingSystem.IsWindows())
        {
            return new NullAudioService();
        }

        var audio = NAudioAudioService.TryCreate();
        audio.SetMusicVolume(Math.Clamp(settings.MusicVolume, 0, 100) / 100.0);
        audio.SetSoundVolume(Math.Clamp(settings.SoundVolume, 0, 100) / 100.0);
        return audio;
    }
}
