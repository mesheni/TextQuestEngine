using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Core;

/// <summary>
/// Аудио-проводка движка: @music/@sound срабатывают при входе в узел (и НЕ повторяются
/// при перерисовке Look), отсутствие файла даёт предупреждение, на концовке музыка стихает.
/// </summary>
public class SceneAudioEngineTests
{
    private sealed class RecordingAudio(List<string> log) : IAudioService
    {
        public void PlayMusic(string filePath, bool loop = true) => log.Add($"MUSIC:{filePath}:loop={loop}");

        public void StopMusic() => log.Add("STOP_MUSIC");

        public void PlaySound(string filePath) => log.Add($"SOUND:{filePath}");

        public void SetMusicVolume(double volume) => log.Add($"MUSIC_VOL:{volume:0.##}");

        public void SetSoundVolume(double volume) => log.Add($"SOUND_VOL:{volume:0.##}");

        public void StopAll() => log.Add("STOP_ALL");

        public void Dispose() => log.Add("DISPOSE");
    }

    private sealed class StubLocator : IAssetLocator
    {
        public string? ResolveAudio(string name)
            => name == "missing" ? null : $"C:/assets/{name}.wav";

        public string? ReadArt(string name) => null;
    }

    /// <summary>Записывающий рендерер: маркеры вызовов в общий с аудио лог (для проверки порядка).</summary>
    private sealed class RecordingRenderer(List<string> log) : IRenderer
    {
        public Task WriteMarkupAsync(string markup, CancellationToken ct)
        {
            log.Add($"MARKUP:{markup}");
            return Task.CompletedTask;
        }

        public Task RuleAsync(string? title = null, CancellationToken ct = default) => Task.CompletedTask;

        public Task FigletTitleAsync(string text, CancellationToken ct) => Task.CompletedTask;

        public Task AsciiArtBlockAsync(string ascii, CancellationToken ct) => Task.CompletedTask;

        public Task LayoutAsync(Func<Task> header, Func<Task> body, Func<Task> footer, CancellationToken ct) => Task.CompletedTask;

        public Task NodePanelAsync(Node node, StoryDocument story, GameState state, CancellationToken ct)
        {
            log.Add($"NODE:{node.Id}");
            return Task.CompletedTask;
        }

        public Task ShowEndingAsync(StoryDocument story, GameState state, CancellationToken ct)
        {
            log.Add($"ENDING:{story.Title}:{state.CurrentNodeId}");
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

    private static StoryDocument Story()
    {
        var start = new Node(
            "start",
            "Старт",
            "",
            [new Choice("Дальше", "ending", null, [])],
            [
                new SceneDirective(SceneDirectiveKind.Music, "theme"),
                new SceneDirective(SceneDirectiveKind.Sound, "creak"),
                new Paragraph("Текст."),
            ]);
        var ending = new Node("ending", "Финал", "", [], [
            new SceneDirective(SceneDirectiveKind.Music, "stop"),
            new Paragraph("Финал."),
        ]);

        return new StoryDocument(
            Guid.NewGuid(),
            "Демо",
            "",
            "start",
            new Dictionary<string, Node>(StringComparer.Ordinal)
            {
                ["start"] = start,
                ["ending"] = ending,
            });
    }

    private static (Engine Engine, List<string> Log) BuildEngine(
        StoryDocument story,
        params Command[] commands)
    {
        var log = new List<string>();
        var engine = new Engine(
            story,
            new RecordingRenderer(log),
            new ScriptedInput(commands),
            saveManager: null,
            new RendererOptions(TypewriterMsPerChar: 0),
            new RecordingAudio(log),
            new StubLocator());
        return (engine, log);
    }

    [Fact]
    public async Task RunAsync_NodeEntry_PlaysMusicAndSoundOnce()
    {
        var story = Story();
        var (engine, log) = BuildEngine(story, new Look(), new Choose(0));

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Finished, result);
        Assert.Equal(
            ["MUSIC:C:/assets/theme.wav:loop=True", "SOUND:C:/assets/creak.wav"],
            log.Where(entry => entry.StartsWith("MUSIC:", StringComparison.Ordinal)
                || entry.StartsWith("SOUND:", StringComparison.Ordinal)).ToList());
    }

    [Fact]
    public async Task RunAsync_LookRedraw_DoesNotRetriggerAudio()
    {
        var story = Story();
        var (engine, log) = BuildEngine(story, new Look());

        _ = await engine.RunAsync();

        Assert.Contains("NODE:start", log);
        Assert.Equal(1, log.Count(entry => entry.StartsWith("MUSIC:", StringComparison.Ordinal)));
        Assert.Equal(1, log.Count(entry => entry.StartsWith("SOUND:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task RunAsync_EndingNode_StopsMusic()
    {
        var story = Story();
        var (engine, log) = BuildEngine(story, new Choose(0));

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Finished, result);
        // Порядок в едином логе: музыка старта → панель старта → STOP (директива узла-концовки)
        // → панель концовки → STOP (движок перед титрами) → ENDING.
        Assert.Equal(
            ["MUSIC:C:/assets/theme.wav:loop=True", "SOUND:C:/assets/creak.wav", "NODE:start"],
            log.Take(3).ToList());
        Assert.Equal(2, log.Count(entry => entry == "STOP_MUSIC"));
        Assert.True(log.LastIndexOf("STOP_MUSIC") < log.FindIndex(entry => entry.StartsWith("ENDING:", StringComparison.Ordinal)),
            "StopMusic — до экрана концовки");
    }

    [Fact]
    public async Task RunAsync_MissingAudio_WarnsAndContinues()
    {
        var story = Story();
        // Заменяем theme на missing: у 'start' первая директива music.
        var start = story.Nodes["start"] with
        {
            Scene = new SceneElement[]
            {
                new SceneDirective(SceneDirectiveKind.Music, "missing"),
            }
                .Concat(story.Nodes["start"].SceneOrEmpty.Skip(1))
                .ToList(),
        };
        story = story with
        {
            Nodes = new Dictionary<string, Node>(story.Nodes, StringComparer.Ordinal)
            {
                ["start"] = start,
            },
        };

        var (engine, log) = BuildEngine(story, new Choose(0));

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Finished, result);
        Assert.DoesNotContain(log, entry => entry.StartsWith("MUSIC:", StringComparison.Ordinal));
        Assert.Contains(log, entry => entry.StartsWith("MARKUP:", StringComparison.Ordinal)
            && entry.Contains("Аудио не найдено", StringComparison.Ordinal));
        // Звук при этом играет.
        Assert.Contains(log, entry => entry.StartsWith("SOUND:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_StopDirectiveInNode_StopsMusic()
    {
        // Узел start: музыка -> стоп. Стоп обрабатывается при том же входе в узел.
        var start = new Node("start", "Старт", "", [], [
            new SceneDirective(SceneDirectiveKind.Music, "theme"),
            new SceneDirective(SceneDirectiveKind.Music, "stop"),
            new Paragraph("Тишина."),
        ]);
        var story = new StoryDocument(
            Guid.NewGuid(),
            "Демо",
            "",
            "start",
            new Dictionary<string, Node>(StringComparer.Ordinal) { ["start"] = start });

        var (engine, log) = BuildEngine(story);

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Finished, result);
        var playIndex = log.FindIndex(entry => entry.StartsWith("MUSIC:", StringComparison.Ordinal));
        var stopIndex = log.IndexOf("STOP_MUSIC");
        Assert.True(playIndex >= 0 && stopIndex > playIndex, "музыка запускается и затем останавливается директивой stop");
    }

    [Fact]
    public async Task RunAsync_NoAudioService_EngineStillWorks()
    {
        var story = Story();
        var log = new List<string>();
        var engine = new Engine(
            story,
            new RecordingRenderer(log),
            new ScriptedInput(new Choose(0)),
            saveManager: null,
            new RendererOptions(TypewriterMsPerChar: 0));

        var result = await engine.RunAsync();

        Assert.Equal(EngineResult.Finished, result);
        Assert.Contains("NODE:ending", log);
    }
}
