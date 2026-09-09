using Spectre.Console;
using Spectre.Console.Testing;
using TextQuestEngine;
using TextQuestEngine.Core;
using TextQuestEngine.Menus;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.App;

/// <summary>
/// Тесты GameApp: цикл «меню → сессия → меню», прямой запуск (--story), коды возврата.
/// Сессии подменяются скриптованным раннером; полный plain-цикл с реальной сессией —
/// в последнем тесте.
/// </summary>
public class GameAppTests
{
    private const string StoryJson = """
        {
          "id": "app-demo", "title": "Демо", "author": "t", "startNodeId": "s",
          "nodes": {
            "s": { "title": "S", "body": "B", "choices": [] }
          }
        }
        """;

    /// <summary>Создаёт временный корень с одним валидным сценарием; возвращает (корень историй, корень сохранений, путь story.json).</summary>
    private static (string StoriesRoot, string SavesDir, string StoryPath) TempDirs()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tqe-app-{Guid.NewGuid():N}");
        var storiesRoot = Path.Combine(root, "stories");
        var demoDir = Path.Combine(storiesRoot, "demo");
        Directory.CreateDirectory(demoDir);
        var storyPath = Path.Combine(demoDir, "story.json");
        File.WriteAllText(storyPath, StoryJson);
        return (storiesRoot, Path.Combine(root, "saves"), storyPath);
    }

    private static void Cleanup(string storiesRoot)
    {
        var root = Path.GetDirectoryName(storiesRoot.TrimEnd(Path.DirectorySeparatorChar))!;
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class ScriptedMenu : IMainMenu
    {
        private readonly Queue<Func<IReadOnlyList<StoryEntry>, MainMenuChoice>> _plans;

        public int ShowCalls { get; private set; }

        public ScriptedMenu(params Func<IReadOnlyList<StoryEntry>, MainMenuChoice>[] plans)
            => _plans = new Queue<Func<IReadOnlyList<StoryEntry>, MainMenuChoice>>(plans);

        public MainMenuChoice Show(
            IReadOnlyList<StoryEntry> stories,
            Func<StoryDocument, IReadOnlyList<string>> listSlots)
        {
            ShowCalls++;
            return _plans.Dequeue()(stories);
        }
    }

    private sealed class ScriptedRunner
    {
        private readonly Queue<Func<EngineResult>> _runs;

        public List<(string Title, string? Slot, bool Splash)> Calls { get; } = [];

        public ScriptedRunner(params Func<EngineResult>[] runs)
            => _runs = new Queue<Func<EngineResult>>(runs);

        public Task<EngineResult> RunAsync(
            IAnsiConsole console,
            CliOptions cli,
            StoryDocument story,
            string? initialSlot,
            bool splash)
        {
            Calls.Add((story.Title, initialSlot, splash));
            return Task.FromResult(_runs.Dequeue()());
        }
    }

    /// <summary>Две сессии из меню (новая игра и «Продолжить» со слотом), затем «Выход».</summary>
    [Fact]
    public async Task Run_MenuLoop_ReturnsToMenuAfterEachSessionUntilExit()
    {
        var (storiesRoot, savesDir, _) = TempDirs();
        try
        {
            var console = new TestConsole();
            var menu = new ScriptedMenu(
                stories => new MainMenuChoice.Play(stories[0], SlotToLoad: null),
                stories => new MainMenuChoice.Play(stories[0], SlotToLoad: "autosave"),
                _ => new MainMenuChoice.Exit());
            var runner = new ScriptedRunner(() => EngineResult.Finished, () => EngineResult.Quit);
            var app = new GameApp(console, new CliOptions(StoryPath: null, SavesDir: savesDir), storiesRoot, menu, runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(0, exitCode);
            Assert.Equal(3, menu.ShowCalls);
            Assert.Equal(2, runner.Calls.Count);
            Assert.Equal(("Демо", null, false), runner.Calls[0]);
            Assert.Equal(("Демо", "autosave", false), runner.Calls[1]);
            Assert.Contains("История завершена", console.Output, StringComparison.Ordinal);
            Assert.Contains("Возврат в меню", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>Ошибка сессии не роняет меню: сообщение и возврат к выбору сценария.</summary>
    [Fact]
    public async Task Run_MenuLoop_SessionError_ReturnsToMenu()
    {
        var (storiesRoot, savesDir, _) = TempDirs();
        try
        {
            var console = new TestConsole();
            var menu = new ScriptedMenu(
                stories => new MainMenuChoice.Play(stories[0], null),
                _ => new MainMenuChoice.Exit());
            var runner = new ScriptedRunner(() => EngineResult.Error);
            var app = new GameApp(console, new CliOptions(null, savesDir), storiesRoot, menu, runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(0, exitCode);
            Assert.Equal(2, menu.ShowCalls);
            Assert.Contains("Ошибка исполнения", console.Output, StringComparison.Ordinal);
            Assert.Contains("Возврат в меню", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>Неожиданное исключение сессии перехватывается, меню продолжает работать.</summary>
    [Fact]
    public async Task Run_MenuLoop_SessionThrowsUnexpected_ContinuesToMenu()
    {
        var (storiesRoot, savesDir, _) = TempDirs();
        try
        {
            var console = new TestConsole();
            var menu = new ScriptedMenu(
                stories => new MainMenuChoice.Play(stories[0], null),
                _ => new MainMenuChoice.Exit());
            var runner = new ScriptedRunner(() => throw new Exception("бум"));
            var app = new GameApp(console, new CliOptions(null, savesDir), storiesRoot, menu, runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(0, exitCode);
            Assert.Equal(2, menu.ShowCalls);
            Assert.Contains("Ошибка исполнения", console.Output, StringComparison.Ordinal);
            Assert.Contains("бум", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>Неинтерактивная консоль: подсказка про --plain, код 1.</summary>
    [Fact]
    public async Task Run_MenuLoop_NonInteractiveConsole_Returns1()
    {
        var (storiesRoot, savesDir, _) = TempDirs();
        try
        {
            var console = new TestConsole();
            var menu = new ScriptedMenu(stories => new MainMenuChoice.Play(stories[0], null));
            var runner = new ScriptedRunner(() => throw new InvalidOperationException("Cannot prompt: non-interactive console."));
            var app = new GameApp(console, new CliOptions(null, savesDir), storiesRoot, menu, runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(1, exitCode);
            Assert.Contains("--plain", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>Пустой каталог историй: сообщение и код 1, меню не показывается.</summary>
    [Fact]
    public async Task Run_MenuLoop_EmptyCatalog_Returns1WithoutMenu()
    {
        var (storiesRoot, savesDir, _) = TempDirs();
        try
        {
            // Убираем единственный сценарий — корень остаётся пустым.
            Directory.Delete(Path.Combine(storiesRoot, "demo"), recursive: true);

            var console = new TestConsole();
            var menu = new ScriptedMenu(_ => new MainMenuChoice.Exit());
            var runner = new ScriptedRunner();
            var app = new GameApp(console, new CliOptions(null, savesDir), storiesRoot, menu, runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(1, exitCode);
            Assert.Equal(0, menu.ShowCalls);
            Assert.Empty(runner.Calls);
            Assert.Contains("Сценарии не найдены", console.Output, StringComparison.Ordinal);
            Assert.Contains("--story", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>Прямой запуск (--story): одна сессия со сплэшем, меню не показывается.</summary>
    [Fact]
    public async Task Run_DirectMode_SingleSessionWithSplash()
    {
        var (storiesRoot, savesDir, storyPath) = TempDirs();
        try
        {
            var console = new TestConsole();
            var menu = new ScriptedMenu(_ => new MainMenuChoice.Exit());
            var runner = new ScriptedRunner(() => EngineResult.Finished);
            var app = new GameApp(console, new CliOptions(storyPath, savesDir), storiesRoot, menu, runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(0, exitCode);
            Assert.Equal(0, menu.ShowCalls);
            var call = Assert.Single(runner.Calls);
            Assert.Equal(("Демо", null, true), call);
            Assert.Contains("История завершена", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>Прямой запуск с ошибкой исполнения: код 1.</summary>
    [Fact]
    public async Task Run_DirectMode_ErrorResult_Returns1()
    {
        var (storiesRoot, savesDir, storyPath) = TempDirs();
        try
        {
            var console = new TestConsole();
            var runner = new ScriptedRunner(() => EngineResult.Error);
            var app = new GameApp(console, new CliOptions(storyPath, savesDir), storiesRoot, new ScriptedMenu(), runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(1, exitCode);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>
    /// Прямой запуск .story-сценария: парсер применяется, сессия получает разобранную историю.
    /// </summary>
    [Fact]
    public async Task Run_DirectMode_ScriptStory_ParsesAndRuns()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tqe-app-{Guid.NewGuid():N}");
        var storiesRoot = Path.Combine(root, "stories");
        var savesDir = Path.Combine(root, "saves");
        Directory.CreateDirectory(storiesRoot);
        var storyPath = Path.Combine(storiesRoot, "script.story");
        File.WriteAllText(storyPath, "story scripted \"Скрипт\"\n\ns:\n    Тело.\n");
        try
        {
            var console = new TestConsole();
            var runner = new ScriptedRunner(() => EngineResult.Finished);
            var app = new GameApp(console, new CliOptions(storyPath, savesDir), storiesRoot, new ScriptedMenu(), runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(0, exitCode);
            Assert.Equal(("Скрипт", null, true), Assert.Single(runner.Calls));
            Assert.Contains("История завершена", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Прямой запуск .story с синтаксической ошибкой: код 1, место ошибки в выводе.</summary>
    [Fact]
    public async Task Run_DirectMode_BrokenScript_Returns1WithLocation()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tqe-app-{Guid.NewGuid():N}");
        var storiesRoot = Path.Combine(root, "stories");
        var savesDir = Path.Combine(root, "saves");
        Directory.CreateDirectory(storiesRoot);
        var storyPath = Path.Combine(storiesRoot, "broken.story");
        File.WriteAllText(storyPath, "s:\n    * Выбор без цели\n");
        try
        {
            var console = new TestConsole();
            var runner = new ScriptedRunner();
            var app = new GameApp(console, new CliOptions(storyPath, savesDir), storiesRoot, new ScriptedMenu(), runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(1, exitCode);
            Assert.Empty(runner.Calls);
            Assert.Contains("Не удалось загрузить историю", console.Output, StringComparison.Ordinal);
            Assert.Contains("broken.story(2,5)", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Прямой запуск с несуществующим файлом: код 1, сессия не стартует.</summary>
    [Fact]
    public async Task Run_DirectMode_MissingStory_Returns1()
    {
        var (storiesRoot, savesDir, storyPath) = TempDirs();
        try
        {
            var console = new TestConsole();
            var runner = new ScriptedRunner();
            var app = new GameApp(
                console,
                new CliOptions(Path.Combine(Path.GetDirectoryName(storyPath)!, "missing.json"), savesDir),
                storiesRoot,
                new ScriptedMenu(),
                runner.RunAsync);

            var exitCode = await app.RunAsync();

            Assert.Equal(1, exitCode);
            Assert.Empty(runner.Calls);
            Assert.Contains("История не найдена", console.Output, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    /// <summary>
    /// Сквозной plain-цикл с реальным меню и реальной сессией: меню → «Новая игра» →
    /// терминальный узел (Finished без ввода) → снова меню → «Выход».
    /// </summary>
    [Fact]
    public async Task Run_FullPlainLoop_MenuSessionMenuExit()
    {
        var (storiesRoot, savesDir, _) = TempDirs();
        try
        {
            var console = new TestConsole();
            console.Profile.Capabilities.Interactive = true;
            var cli = new CliOptions(StoryPath: null, SavesDir: savesDir, NoTypewriter: true, Plain: true);
            var app = new GameApp(console, cli, storiesRoot, new MainMenu(console));

            console.Input.PushKey(ConsoleKey.Enter);      // сценарий «Демо»
            console.Input.PushKey(ConsoleKey.Enter);      // «Новая игра»
            // Сессия: единственный узел без выборов -> Finished без ввода игрока.
            console.Input.PushKey(ConsoleKey.DownArrow);  // «Выход»
            console.Input.PushKey(ConsoleKey.Enter);

            var exitCode = await app.RunAsync();

            Assert.Equal(0, exitCode);
            Assert.Contains("История завершена", console.Output, StringComparison.Ordinal);
            Assert.Contains("Возврат в меню", console.Output, StringComparison.Ordinal);

            // Меню показано снова после сессии (SelectionPrompt в TestConsole пишет
            // промежуточные рендеры на каждое нажатие — точное число вхождений нестабильно).
            var menuShown = CountOccurrences(console.Output, "Выберите сценарий");
            Assert.True(menuShown >= 2, $"Меню должно быть показано повторно после сессии (найдено {menuShown}).");
        }
        finally
        {
            Cleanup(storiesRoot);
        }
    }

    private static int CountOccurrences(string text, string substring)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(substring, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += substring.Length;
        }

        return count;
    }
}
