using System.Reflection;
using System.Text.Json;
using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Core.Saving;
using TextQuestEngine.Rendering;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Integration;

/// <summary>
/// Golden-state интеграционный тест: детерминированный replay демо-истории «Фонарь»
/// через ScriptedInput (без реального SelectionPrompt и wall-clock), чекпойнты против
/// embedded golden-снимков, save+resume round-trip с реальным SaveManager.
/// </summary>
public class GoldenReplayTests
{
    private const string GatedChoiceLabel = "Осмотреть статую";
    private const string SlipAwayChoiceLabel = "Толкнуть статую";

    private static readonly string StoryPath =
        Path.Combine(AppContext.BaseDirectory, "stories", "TheLantern", "story.story");

    private static readonly JsonSerializerOptions CamelCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Полный replay: run1 (Choose(0) -> Choose(1) -> Choose(0) -> Save -> Choose(0) -> Quit),
    /// run2 (Load -> Choose(1) до концовки). 5 golden-чекпойнтов, save/resume идентичность,
    /// гейтовый выбор отсутствует после ClearFlag.
    /// </summary>
    [Fact]
    public async Task GoldenReplay_SaveResume_MatchesAllCheckpoints()
    {
        var story = new StoryLoader().Load(StoryPath);
        var savesRoot = Path.Combine(Path.GetTempPath(), $"tqe-replay-{Guid.NewGuid():N}");
        var saveManager = new SaveManager(savesRoot, story.StringId, story.Id.ToString());
        try
        {
            // --- Run 1: детерминированный скрипт до сохранения и выхода ---
            var console1 = new TestConsole();
            var script1 = new ScriptedInput(
                new Choose(0),  // start -> hall (фонарь зажжён)
                new Choose(1),  // hall -> trap (толкнуть статую)
                new Choose(0),  // trap -> cellar
                new Save("slot1"), // чекпойнт сохранения (cellar)
                new Choose(0),  // cellar -> hall (ручей гасит фонарь: ClearFlag lit_lantern)
                new Quit());
            var engine1 = new Engine(
                story,
                new SpectreConsoleRenderer(console1, new RendererOptions(TypewriterMsPerChar: 0)),
                script1,
                saveManager,
                new RendererOptions(TypewriterMsPerChar: 0));

            var result1 = await engine1.RunAsync();
            Assert.Equal(EngineResult.Quit, result1);

            // Чекпойнты: состояние на N-м вызове ReadCommand = после (N-1)-й команды.
            Assert.Equal(LoadGolden("golden_1.json"), script1.StateCalls[1], GameState.ValueComparer); // hall, lit_lantern
            Assert.Equal(LoadGolden("golden_2.json"), script1.StateCalls[2], GameState.ValueComparer); // trap
            Assert.Equal(LoadGolden("golden_3.json"), script1.StateCalls[3], GameState.ValueComparer); // cellar (сохранено)

            // Сохранённый снимок равен чекпойнту сохранения.
            var savedState = saveManager.Load("slot1");
            Assert.NotNull(savedState);
            Assert.Equal(LoadGolden("golden_3.json"), savedState, GameState.ValueComparer);

            // Чекпойнт после ClearFlag: фонарь погас, lit_lantern отсутствует.
            Assert.Equal(LoadGolden("golden_4.json"), script1.StateCalls[5], GameState.ValueComparer);

            // Гейтовый выбор корректно отсутствует: до ClearFlag (hall с зажжённым фонарём) —
            // был, после (AvailableCalls[5]) — исчез. Проверка на записанных available-списках
            // (render-вывод здесь не доказательство: ScriptedInput не рендерит SelectionPrompt).
            var gatedCall = script1.AvailableCalls[5];
            Assert.Contains(script1.AvailableCalls[1], choice => choice.Label == GatedChoiceLabel);
            Assert.DoesNotContain(gatedCall, choice => choice.Label == GatedChoiceLabel);
            Assert.Contains(gatedCall, choice => choice.Label == SlipAwayChoiceLabel);

            // --- Run 2: resume из слота до концовки ---
            var console2 = new TestConsole();
            var script2 = new ScriptedInput(
                new Load("slot1"),
                new Choose(1)); // cellar -> ending_lost (Пойти вглубь)
            var engine2 = new Engine(
                story,
                new SpectreConsoleRenderer(console2, new RendererOptions(TypewriterMsPerChar: 0)),
                script2,
                saveManager,
                new RendererOptions(TypewriterMsPerChar: 0));

            var result2 = await engine2.RunAsync();
            Assert.Equal(EngineResult.Finished, result2);

            // Save/resume: состояние после Load идентично состоянию до Quit (CurrentNodeId включён).
            Assert.Equal("cellar", savedState!.CurrentNodeId);
            Assert.Equal("cellar", script2.StateCalls[1].CurrentNodeId);
            Assert.Equal(savedState, script2.StateCalls[1], GameState.ValueComparer);

            // Финальный чекпойнт концовки.
            Assert.Equal(LoadGolden("golden_5.json"), engine2.State, GameState.ValueComparer);
        }
        finally
        {
            if (Directory.Exists(savesRoot))
            {
                Directory.Delete(savesRoot, recursive: true);
            }
        }
    }

    /// <summary>Загружает golden-снимок из embedded-ресурсов проекта тестов.</summary>
    private static GameState LoadGolden(string fileName)
    {
        // Manifest-имя строится от корневого namespace проекта: TextQuestEngine.Tests.Expected.<file>.
        var resourceName = $"TextQuestEngine.Tests.Expected.{fileName}";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded-ресурс не найден: {resourceName}");
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        return JsonSerializer.Deserialize<GameState>(json, CamelCaseOptions)
            ?? throw new InvalidOperationException($"Golden-снимок пуст: {fileName}");
    }

    /// <summary>
    /// Скриптовый IInput: пред-очередённая последовательность команд (БЕЗ SelectionPrompt
    /// и TestConsole.Input.PushText — полностью детерминированный replay). Записывает
    /// состояние и выжившие выборы на каждый вызов ReadCommand. ReadText не нужен — null.
    /// </summary>
    private sealed class ScriptedInput : IInput
    {
        private readonly Queue<Command> _commands;

        public List<GameState> StateCalls { get; } = new();

        public List<IReadOnlyList<Choice>> AvailableCalls { get; } = new();

        public ScriptedInput(params Command[] commands) => _commands = new Queue<Command>(commands);

        public Command ReadCommand(IReadOnlyList<Choice> available, GameState state)
        {
            StateCalls.Add(state);
            AvailableCalls.Add(available);
            return _commands.Count > 0 ? _commands.Dequeue() : new Quit();
        }

        public string? ReadText(string prompt) => null;
    }
}
