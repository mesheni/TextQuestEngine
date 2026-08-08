using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Core;

/// <summary>
/// Тесты цикла Engine: скриптовый ввод + записывающий рендерер.
/// </summary>
public class EngineTests
{
    private static StoryDocument TwoNodeStory()
        => new(
            Guid.NewGuid(),
            "Test",
            "test",
            "n1",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["n1"] = new Node("n1", "Start", "Body",
                    [new Choice("Идти в пещеру", "n2", null, [new SetFlag("lit", true)])]),
                ["n2"] = new Node("n2", "Cave", "Темно.",
                    [new Choice("Вернуться", "n1", null, [])]),
            });

    /// <summary>
    /// Скрипт Choose(0) затем Quit: состояние сместилось в n2, сайд-эффект применён,
    /// первый узел отрендерен ровно один раз, результат — Quit.
    /// </summary>
    [Fact]
    public async Task RunAsync_ChooseThenQuit_AppliesEffectsAndMovesState()
    {
        var renderer = new RecordingRenderer();
        var engine = new Engine(
            TwoNodeStory(),
            renderer,
            new ScriptedInput(new Choose(0), new Quit()),
            saveManager: null,
            new RendererOptions());

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Quit, result);
        Assert.Equal("n2", engine.State.CurrentNodeId);
        Assert.True(engine.State.Flags["lit"]);
        Assert.Contains("n1", engine.State.Visited);
        Assert.Contains("n2", engine.State.Visited);
        Assert.Equal(1, renderer.Log.Count(entry => entry == "NODE:n1"));
        Assert.Equal(1, renderer.Log.Count(entry => entry == "NODE:n2"));
    }

    /// <summary>
    /// Терминальный узел без выборов: результат Finished, END-маркер отрендерен.
    /// </summary>
    [Fact]
    public async Task RunAsync_TerminalNode_ReturnsFinishedAndRendersEndMarker()
    {
        var story = new StoryDocument(
            Guid.NewGuid(),
            "Test",
            "test",
            "n1",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["n1"] = new Node("n1", "End", "Свобода.", []),
            });

        var renderer = new RecordingRenderer();
        var engine = new Engine(story, renderer, new ScriptedInput(), saveManager: null, new RendererOptions());

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Finished, result);
        Assert.Contains("RULE:- END -", renderer.Log);
    }

    /// <summary>
    /// QA failure: Choose(7) (out-of-range) отклоняется как невалидный, цикл продолжается без краша
    /// и завершается по Quit; узел отрендерен повторно.
    /// </summary>
    [Fact]
    public async Task RunAsync_OutOfRangeChoose_IsRejectedAndLoopContinues()
    {
        var renderer = new RecordingRenderer();
        var engine = new Engine(
            TwoNodeStory(),
            renderer,
            new ScriptedInput(new Choose(7), new Quit()),
            saveManager: null,
            new RendererOptions());

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Quit, result);
        Assert.Contains("MARKUP:Неверный выбор.", renderer.Log);
        Assert.Equal(2, renderer.Log.Count(entry => entry == "NODE:n1"));
    }

    /// <summary>
    /// Текущий узел отсутствует в истории: результат Error, без краша.
    /// </summary>
    [Fact]
    public async Task RunAsync_MissingCurrentNode_ReturnsError()
    {
        var story = new StoryDocument(
            Guid.NewGuid(),
            "Test",
            "test",
            "missing",
            new Dictionary<string, Node>(StringComparer.Ordinal));

        var renderer = new RecordingRenderer();
        var engine = new Engine(story, renderer, new ScriptedInput(), saveManager: null, new RendererOptions());

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Error, result);
        Assert.Contains("MARKUP:Ошибка: узел 'missing' не найден в истории.", renderer.Log);
    }

    /// <summary>
    /// Загрузка несуществующего слота: SaveManager (T8) бросает FileNotFoundException —
    /// движок перехватывает, цикл продолжается без краша.
    /// </summary>
    [Fact]
    public async Task RunAsync_LoadMissingSlot_CatchesFileNotFoundAndContinues()
    {
        var renderer = new RecordingRenderer();
        var engine = new Engine(
            TwoNodeStory(),
            renderer,
            new ScriptedInput(new Load("nonexistent"), new Quit()),
            new ThrowingSaveManager(),
            new RendererOptions());

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Quit, result);
        Assert.Contains("MARKUP:Слот 'nonexistent' не найден.", renderer.Log);
    }

    // --- Фейки ---

    /// <summary>Записывающий рендерер: каждый вызов добавляет маркер в Log.</summary>
    private sealed class RecordingRenderer : IRenderer
    {
        public List<string> Log { get; } = new();

        public Task WriteMarkupAsync(string markup, CancellationToken ct)
        {
            Log.Add($"MARKUP:{markup}");
            return Task.CompletedTask;
        }

        public Task RuleAsync(string? title = null, CancellationToken ct = default)
        {
            Log.Add($"RULE:{title}");
            return Task.CompletedTask;
        }

        public Task FigletTitleAsync(string text, CancellationToken ct)
        {
            Log.Add($"FIGLET:{text}");
            return Task.CompletedTask;
        }

        public Task AsciiArtBlockAsync(string ascii, CancellationToken ct)
        {
            Log.Add($"ASCII:{ascii}");
            return Task.CompletedTask;
        }

        public Task LayoutAsync(Func<Task> header, Func<Task> body, Func<Task> footer, CancellationToken ct)
        {
            Log.Add("LAYOUT");
            return Task.CompletedTask;
        }

        public Task NodePanelAsync(Node node, GameState state, CancellationToken ct)
        {
            Log.Add($"NODE:{node.Id}");
            return Task.CompletedTask;
        }
    }

    /// <summary>Скриптовый ввод: команды из очереди, пустая очередь — Quit.</summary>
    private sealed class ScriptedInput : IInput
    {
        private readonly Queue<Command> _commands;

        public ScriptedInput(params Command[] commands) => _commands = new Queue<Command>(commands);

        public Command ReadCommand(IReadOnlyList<Choice> available, GameState state)
            => _commands.Count > 0 ? _commands.Dequeue() : new Quit();

        public string? ReadText(string prompt) => null;
    }

    /// <summary>Фейк SaveManager: Load всегда бросает FileNotFoundException (слот не существует).</summary>
    private sealed class ThrowingSaveManager : ISaveManager
    {
        public string Save(GameState state, string slotName) => throw new NotSupportedException();

        public GameState? Load(string slotName) => throw new FileNotFoundException($"Слот '{slotName}' не найден.");

        public IReadOnlyList<string> ListSlots() => throw new NotSupportedException();

        public void Delete(string slotName) => throw new NotSupportedException();
    }
}
