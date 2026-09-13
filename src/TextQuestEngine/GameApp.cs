using System.Text.Json;
using Spectre.Console;
using TextQuestEngine.Core;
using TextQuestEngine.Core.Saving;
using TextQuestEngine.Menus;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Validation;

namespace TextQuestEngine;

/// <summary>
/// Цикл приложения: прямой запуск сценария (<c>--story</c>) либо меню сценариев
/// с возвратом в меню после каждой сессии — завершение истории/выход из неё
/// не завершает процесс.
/// </summary>
public sealed class GameApp
{
    private readonly IAnsiConsole _console;
    private readonly CliOptions _cli;
    private readonly string _storiesRoot;
    private readonly IMainMenu _menu;
    private readonly ISettingsStore _settingsStore;
    private readonly SessionRunner _runSession;
    private EngineSettings _settings;

    /// <summary>Запускает одну игровую сессию (see <see cref="GameSession.RunAsync"/>).</summary>
    public delegate Task<EngineResult> SessionRunner(
        IAnsiConsole console,
        CliOptions cli,
        StoryDocument story,
        string? initialSlot,
        bool splash,
        EngineSettings settings,
        string? storyDir);

    /// <summary>Создаёт приложение.</summary>
    /// <param name="console">Консоль Spectre.</param>
    /// <param name="cli">Опции командной строки.</param>
    /// <param name="storiesRoot">Корень историй для меню (конвенция stories/&lt;Name&gt;/story.story).</param>
    /// <param name="menu">Главное меню (инъекция для тестов).</param>
    /// <param name="settingsStore">Хранилище настроек (инъекция для тестов; по умолчанию — без сохранения).</param>
    /// <param name="runSession">Раннер сессий (инъекция для тестов; по умолчанию <see cref="GameSession"/>).</param>
    public GameApp(
        IAnsiConsole console,
        CliOptions cli,
        string storiesRoot,
        IMainMenu menu,
        ISettingsStore? settingsStore = null,
        SessionRunner? runSession = null)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _cli = cli ?? throw new ArgumentNullException(nameof(cli));
        _storiesRoot = storiesRoot ?? throw new ArgumentNullException(nameof(storiesRoot));
        _menu = menu ?? throw new ArgumentNullException(nameof(menu));
        _settingsStore = settingsStore ?? new NullSettingsStore();
        _settings = _settingsStore.Load();
        _runSession = runSession ?? GameSession.RunAsync;
    }

    /// <summary>Запускает приложение; возврат — код процесса.</summary>
    public async Task<int> RunAsync()
        => _cli.StoryPath is null
            ? await RunMenuLoopAsync()
            : await RunDirectAsync();

    /// <summary>
    /// Прямой запуск (--story): загрузка, валидация, одна сессия, текущие коды возврата.
    /// </summary>
    private async Task<int> RunDirectAsync()
    {
        StoryDocument story;
        try
        {
            story = new StoryLoader().Load(_cli.StoryPath!);
        }
        catch (FileNotFoundException)
        {
            _console.MarkupLine($"[red]История не найдена:[/] {MarkupSanitizer.Escape(_cli.StoryPath!)}");
            return 1;
        }
        catch (Exception ex) when (
            ex is JsonException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            // ArgumentException: null label выбора проходит STJ-десериализацию и падает в guard'е модели.
            _console.MarkupLine($"[red]Не удалось загрузить историю:[/] {MarkupSanitizer.Escape(ex.Message)}");
            return 1;
        }

        var storyDir = Path.GetDirectoryName(Path.GetFullPath(_cli.StoryPath!));
        var validation = new StoryValidator().Validate(story, storyDir);
        foreach (var error in validation.Errors)
        {
            var color = error.Level == ValidationErrorLevel.Error ? "red" : "yellow";
            _console.MarkupLine($"[{color}]{error.Level}:[/] {MarkupSanitizer.Escape(error.Message)}");
        }

        if (validation.HasErrors)
        {
            return 1;
        }

        EngineResult result;
        try
        {
            result = await _runSession(_console, _cli, story, initialSlot: null, splash: true, _settings, storyDir);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("non-interactive", StringComparison.Ordinal))
        {
            // Spectre бросает это при перенаправленном stdin/stdout: подсказываем фолбэк.
            _console.MarkupLine("[red]Требуется интерактивный терминал.[/] Для перенаправлённого ввода/вывода запустите с [bold]--plain[/].");
            return 1;
        }
        catch (IOException)
        {
            // «Неверный дескриптор» из ConsolePal при недоступной консоли (headless-запуск).
            var hint = _cli.Plain ? string.Empty : " Для перенаправлённого ввода/вывода запустите с [bold]--plain[/].";
            _console.MarkupLine($"[red]Ввод недоступен: требуется интерактивный терминал.[/]{hint}");
            return 1;
        }
        catch (Exception ex)
        {
            // Последняя линия обороны: любое непредвиденное — внятное сообщение вместо стектрейса.
            _console.MarkupLine($"[red]Ошибка исполнения:[/] {MarkupSanitizer.Escape(ex.Message)}");
            return 1;
        }

        PrintResult(result, toMenu: false);
        return result == EngineResult.Error ? 1 : 0;
    }

    /// <summary>
    /// Меню сценариев: сессия → возврат в меню → снова меню, пока игрок не выберет «Выход».
    /// </summary>
    private async Task<int> RunMenuLoopAsync()
    {
        var catalog = new StoryCatalog().Discover(_storiesRoot);

        foreach (var failure in catalog.Failures)
        {
            _console.MarkupLine($"[yellow]Сценарий пропущен:[/] {MarkupSanitizer.Escape(failure)}");
        }

        if (catalog.Stories.Count == 0)
        {
            _console.MarkupLine($"[red]Сценарии не найдены в[/] {MarkupSanitizer.Escape(_storiesRoot)}.");
            _console.MarkupLine("Укажите конкретный файл истории через [bold]--story <path>[/].");
            return 1;
        }

        // Сплэш один раз за запуск; figlet — только латиница (Spectre.Console 0.57.2).
        _console.Write(new FigletText("TextQuestEngine"));
        _console.WriteLine();

        while (true)
        {
            MainMenuChoice choice;
            try
            {
                choice = _menu.Show(catalog.Stories, ListSlots);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("non-interactive", StringComparison.Ordinal))
            {
                _console.MarkupLine("[red]Требуется интерактивный терминал.[/] Для перенаправлённого ввода/вывода запустите с [bold]--plain[/].");
                return 1;
            }
            catch (IOException)
            {
                _console.MarkupLine("[red]Ввод недоступен: требуется интерактивный терминал.[/]");
                return 1;
            }

            if (choice is MainMenuChoice.Exit)
            {
                return 0;
            }

            if (choice is MainMenuChoice.Settings)
            {
                var updated = _menu.ShowSettings(_settings);
                if (updated != _settings)
                {
                    _settings = updated;
                    _settingsStore.Save(updated);
                }

                continue;
            }

            var play = (MainMenuChoice.Play)choice;
            var result = EngineResult.Error;
            try
            {
                var storyDir = Path.GetDirectoryName(Path.GetFullPath(play.Story.SourcePath));
                result = await _runSession(_console, _cli, play.Story.Story, play.SlotToLoad, splash: false, _settings, storyDir);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("non-interactive", StringComparison.Ordinal))
            {
                _console.MarkupLine("[red]Требуется интерактивный терминал.[/] Для перенаправлённого ввода/вывода запустите с [bold]--plain[/].");
                return 1;
            }
            catch (IOException)
            {
                _console.MarkupLine("[red]Ввод недоступен: требуется интерактивный терминал.[/]");
                return 1;
            }
            catch (Exception ex)
            {
                // Сбой одной сессии не должен ронять всё меню.
                _console.MarkupLine($"[red]Ошибка исполнения:[/] {MarkupSanitizer.Escape(ex.Message)}");
                continue;
            }

            PrintResult(result, toMenu: true);
        }
    }

    /// <summary>Слоты сохранений сценария (привязка: каждый сценарий видит только свои слоты).</summary>
    private IReadOnlyList<string> ListSlots(StoryDocument story)
        => new SaveManager(_cli.SavesDir, story.StringId, story.Id.ToString()).ListSlots();

    private void PrintResult(EngineResult result, bool toMenu)
    {
        var line = (result, toMenu) switch
        {
            (EngineResult.Finished, false) => "[green]История завершена.[/]",
            (EngineResult.Finished, true) => "[green]История завершена.[/] Возврат в меню.",
            (EngineResult.Quit, false) => "[yellow]Выход из игры.[/]",
            (EngineResult.Quit, true) => "[grey]Возврат в меню.[/]",
            (_, false) => "[red]Ошибка исполнения.[/]",
            (_, true) => "[red]Ошибка исполнения.[/] Возврат в меню.",
        };
        _console.MarkupLine(line);
    }
}
