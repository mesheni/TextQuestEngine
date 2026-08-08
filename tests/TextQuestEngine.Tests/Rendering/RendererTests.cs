using Spectre.Console;
using Spectre.Console.Testing;
using TextQuestEngine.Core;
using TextQuestEngine.Rendering;
using Xunit;

namespace TextQuestEngine.Tests.Rendering;

/// <summary>
/// Тесты SpectreConsoleRenderer поверх встроенного TestConsole (без кастомной обёртки).
/// </summary>
public class RendererTests
{
    private static (SpectreConsoleRenderer Renderer, TestConsole Console) CreateRenderer(
        RendererOptions? options = null)
    {
        var console = new TestConsole();
        return (new SpectreConsoleRenderer(console, options ?? new RendererOptions(TypewriterMsPerChar: 0)), console);
    }

    [Fact]
    public async Task WriteMarkupAsync_RendersMarkupText()
    {
        var (renderer, console) = CreateRenderer();

        await renderer.WriteMarkupAsync("[red]hi[/]", default);

        Assert.Contains("hi", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RuleAsync_RendersRuleWithTitle()
    {
        var (renderer, console) = CreateRenderer();

        await renderer.RuleAsync("ch1", default);

        Assert.Contains("ch1", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FigletTitleAsync_RendersFigletText()
    {
        var (renderer, console) = CreateRenderer();

        await renderer.FigletTitleAsync("TQE", default);

        // Дефолтный figlet-шрифт рисует буквы символьными формами (|, _, /, \),
        // литерала "TQE" в выводе нет; проверяем характерные элементы арта.
        Assert.Contains("_____", console.Output, StringComparison.Ordinal);
        Assert.Contains("|", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AsciiArtBlockAsync_RendersPanelWithAsciiContent()
    {
        var (renderer, console) = CreateRenderer();

        await renderer.AsciiArtBlockAsync("  .-.  ", default);

        Assert.Contains(".-.", console.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LayoutAsync_RendersSectionsInOrder()
    {
        var (renderer, console) = CreateRenderer();
        var order = new List<string>();

        await renderer.LayoutAsync(
            async () =>
            {
                order.Add("header");
                await renderer.WriteMarkupAsync("H", default);
            },
            async () =>
            {
                order.Add("body");
                await renderer.WriteMarkupAsync("B", default);
            },
            async () =>
            {
                order.Add("footer");
                await renderer.WriteMarkupAsync("F", default);
            },
            default);

        Assert.Equal(new[] { "header", "body", "footer" }, order);
        Assert.Contains("H", console.Output, StringComparison.Ordinal);
        Assert.Contains("B", console.Output, StringComparison.Ordinal);
        Assert.Contains("F", console.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// QA failure: некорректный markup — исключение прокидывается наружу.
    /// ПРИМЕЧАНИЕ: в Spectre.Console 0.57.2 тип MarkupException отсутствует —
    /// непарный тег даёт InvalidOperationException («Unbalanced markup stack»).
    /// </summary>
    [Fact]
    public void WriteMarkupAsync_InvalidMarkup_Throws()
    {
        var (renderer, _) = CreateRenderer();

        var exception = Record.Exception(() => (object?)renderer.WriteMarkupAsync("[red]unterminated", default));

        Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains("Unbalanced markup", exception!.Message, StringComparison.Ordinal);
    }
}
