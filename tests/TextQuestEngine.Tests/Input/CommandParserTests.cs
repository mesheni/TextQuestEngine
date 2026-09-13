using TextQuestEngine.Core;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Model;
using Xunit;

namespace TextQuestEngine.Tests.Input;

/// <summary>
/// Тесты CommandParser: маппинг глаголов на подтипы Command union (T7), failure-сценарии.
/// </summary>
public class CommandParserTests
{
    private static CommandParser CreateParser(out RecordingRenderer renderer)
    {
        renderer = new RecordingRenderer();
        return new CommandParser(renderer);
    }

    [Theory]
    [InlineData("look", typeof(Look))]
    [InlineData("l", typeof(Look))]
    [InlineData("inventory", typeof(Inventory))]
    [InlineData("inv", typeof(Inventory))]
    [InlineData("i", typeof(Inventory))]
    [InlineData("save", typeof(Save))]
    [InlineData("save slot1", typeof(Save))]
    [InlineData("load slot1", typeof(Load))]
    [InlineData("quit", typeof(Quit))]
    [InlineData("q", typeof(Quit))]
    [InlineData("help", typeof(Help))]
    [InlineData("?", typeof(Help))]
    [InlineData("go cave", typeof(UnknownCommand))]
    [InlineData("xyz", typeof(UnknownCommand))]
    public async Task ParseAsync_KnownVerbs_ReturnExpectedCommandType(string text, Type expectedType)
    {
        var parser = CreateParser(out _);

        var command = await parser.ParseAsync(text, default);

        Assert.IsType(expectedType, command);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ParseAsync_EmptyOrWhitespace_ReturnsIgnoredCommand(string text)
    {
        var parser = CreateParser(out _);

        var command = await parser.ParseAsync(text, default);

        Assert.IsType<IgnoredCommand>(command);
    }

    [Fact]
    public async Task ParseAsync_CaseInsensitive_ReturnsSameCommands()
    {
        var parser = CreateParser(out _);

        Assert.IsType<Look>(await parser.ParseAsync("LOOK", default));
        Assert.IsType<Inventory>(await parser.ParseAsync("Inventory", default));
        Assert.IsType<Quit>(await parser.ParseAsync("Q", default));
        Assert.IsType<Load>(await parser.ParseAsync("LOAD Slot1", default));
    }

    [Fact]
    public async Task ParseAsync_SaveWithSlot_CarriesSlotName()
    {
        var parser = CreateParser(out _);

        var save = Assert.IsType<Save>(await parser.ParseAsync("save slot1", default));
        Assert.Equal("slot1", save.SlotName);

        var autosave = Assert.IsType<Save>(await parser.ParseAsync("save", default));
        Assert.Null(autosave.SlotName);
    }

    [Fact]
    public async Task ParseAsync_LoadWithSlot_CarriesSlotName()
    {
        var parser = CreateParser(out _);

        var load = Assert.IsType<Load>(await parser.ParseAsync("load slot1", default));
        Assert.Equal("slot1", load.SlotName);
    }

    [Fact]
    public async Task ParseAsync_UnknownVerb_ReturnsUnknownCommandWithOriginalText()
    {
        var parser = CreateParser(out _);

        var unknown = Assert.IsType<UnknownCommand>(await parser.ParseAsync("xyz", default));
        Assert.Equal("xyz", unknown.Text);
    }

    /// <summary>
    /// "load" без слота: IgnoredCommand (подсказка уже сказала игроку всё нужное —
    /// второе «Неизвестная команда» поверх подсказки было бы шумом) + подсказка "load <slot>".
    /// </summary>
    [Fact]
    public async Task ParseAsync_LoadWithoutSlot_ReturnsIgnoredCommandAndRendersHint()
    {
        var parser = CreateParser(out var renderer);

        var command = await parser.ParseAsync("load", default);

        Assert.IsType<IgnoredCommand>(command);
        Assert.Contains("MARKUP:Подсказка: load <slot>", renderer.Log);
        // Дубля «Неизвестная команда: load» больше нет — только подсказка.
        Assert.DoesNotContain(renderer.Log, entry => entry.Contains("Неизвестная команда"));
    }

    /// <summary>Простой записывающий рендерер для тестов парсера.</summary>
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

        public Task NodePanelAsync(Node node, StoryDocument story, GameState state, CancellationToken ct)
        {
            Log.Add($"NODE:{node.Id}");
            return Task.CompletedTask;
        }

        public Task ShowEndingAsync(StoryDocument story, GameState state, CancellationToken ct)
        {
            Log.Add("ENDING");
            return Task.CompletedTask;
        }
    }
}
