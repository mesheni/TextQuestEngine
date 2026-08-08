using System.Text;
using System.Text.RegularExpressions;
using Spectre.Console;
using Spectre.Console.Rendering;
using TextQuestEngine.Core;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Rendering;

/// <summary>
/// Рендерер на базе Spectre.Console: реализует async-<see cref="IRenderer"/> (T7).
/// <see cref="RendererOptions.PanelBorderStyle"/> (Spectre-свободный enum из Core) маппится
/// в <see cref="BoxBorder"/>. Эффект печатной машинки: текст дробится на markup-теги
/// и plain-text-раны; видимые символы выводятся посимвольно с задержкой
/// <see cref="RendererOptions.TypewriterMsPerChar"/> (0 — мгновенно).
/// </summary>
public sealed class SpectreConsoleRenderer : IRenderer
{
    private static readonly Regex MarkupTagRegex = new(@"\[[^\]]+\]", RegexOptions.Compiled);

    private readonly IAnsiConsole _console;
    private readonly RendererOptions _options;
    private readonly BoxBorder _border;

    /// <summary>Создаёт рендерер над консолью Spectre.</summary>
    /// <param name="console">Консоль (в тестах — <c>Spectre.Console.Testing.TestConsole</c>).</param>
    /// <param name="options">Настройки рендеринга.</param>
    public SpectreConsoleRenderer(IAnsiConsole console, RendererOptions options)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _border = options.PanelBorderStyle switch
        {
            Core.PanelBorderStyle.Rounded => BoxBorder.Rounded,
            Core.PanelBorderStyle.Double => BoxBorder.Double,
            // BoxBorder.Single не существует в Spectre.Console 0.57.2 —
            // ближайший эквивалент одинарной линии — BoxBorder.Square.
            Core.PanelBorderStyle.Single => BoxBorder.Square,
            Core.PanelBorderStyle.Heavy => BoxBorder.Heavy,
            Core.PanelBorderStyle.None => BoxBorder.None,
            _ => throw new ArgumentOutOfRangeException(
                nameof(options.PanelBorderStyle),
                options.PanelBorderStyle,
                $"Неизвестный стиль рамки: {options.PanelBorderStyle}."),
        };
    }

    /// <inheritdoc/>
    public Task WriteMarkupAsync(string markup, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(markup);

        // Ранняя синхронная валидация: плохой markup бросает ДО асинхронного рендеринга (контракт T9).
        _ = new Markup(markup);

        return WriteTypewriterAsync(markup, ct);
    }

    /// <inheritdoc/>
    public Task RuleAsync(string? title = null, CancellationToken ct = default)
    {
        _console.Write(new Rule(title ?? string.Empty));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task FigletTitleAsync(string text, CancellationToken ct)
    {
        // Дефолтный шрифт: new FigletText(text) — свойство FigletText.DefaultFont отсутствует.
        _console.Write(new FigletText(text));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task AsciiArtBlockAsync(string ascii, CancellationToken ct)
    {
        // Без CanvasImage: пиксельная отрисовка запрещена ограждениями плана.
        _console.Write(new Panel(new Text(ascii)) { Border = _border });
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task LayoutAsync(Func<Task> header, Func<Task> body, Func<Task> footer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(footer);

        await header();
        await body();
        await footer();
    }

    /// <inheritdoc/>
    public Task NodePanelAsync(Node node, GameState state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(node);

        // Ранняя синхронная валидация тела: произвольный валидный Spectre markup проходит насквозь.
        _ = new Markup(node.Body);

        return WriteNodePanelAsync(node, ct);
    }

    /// <summary>
    /// Печатная машинка на уровне консоли: markup-теги учитываются (стиль видимых символов
    /// сохраняется обёрткой в активные теги), видимые символы — с задержкой.
    /// </summary>
    private async Task WriteTypewriterAsync(string text, CancellationToken ct)
    {
        var msPerChar = _options.TypewriterMsPerChar;
        var openTags = new List<string>();

        foreach (var (segment, isTag) in Tokenize(text))
        {
            if (isTag)
            {
                // Голые теги не эмитятся: Markup(tag) в 0.57.2 бросает
                // InvalidOperationException ("malformed markup tag") — только учёт для стиля.
                UpdateTagStack(openTags, segment);
                continue;
            }

            foreach (var ch in segment)
            {
                _console.Write(new Markup(Wrap(openTags, ch.ToString())));
                msPerChar = await DelayAsync(msPerChar, ct);
            }
        }
    }

    /// <summary>
    /// Раскладка узла: строка заголовка (Markup), Rule, тело печатной машинки внутри Panel,
    /// затем пустое правило-разделитель.
    /// </summary>
    private async Task WriteNodePanelAsync(Node node, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(node.Title))
        {
            _console.Write(new Markup(node.Title));
        }

        _console.Write(new Rule(string.Empty));

        var msPerChar = _options.TypewriterMsPerChar;
        if (msPerChar == 0)
        {
            // Мгновенный режим (в тестах): панель пишется целиком без LiveDisplay-перерисовок.
            _console.Write(CreateBodyPanel(new Markup(node.Body)));
        }
        else
        {
            await WritePanelTypewriterAsync(node.Body, ct);
        }

        // Пустое правило-разделитель после панели.
        _console.Write(new Rule(string.Empty));
    }

    private async Task WritePanelTypewriterAsync(string body, CancellationToken ct)
    {
        var msPerChar = _options.TypewriterMsPerChar;
        var openTags = new List<string>();
        var styledBuffer = new StringBuilder();

        var live = _console.Live(CreateBodyPanel(new Markup(string.Empty)));
        await live.StartAsync(async context =>
        {
            foreach (var (segment, isTag) in Tokenize(body))
            {
                if (isTag)
                {
                    UpdateTagStack(openTags, segment);
                    continue;
                }

                foreach (var ch in segment)
                {
                    // Буфер хранит УЖЕ обёрнутые символы, чтобы ранее набранный
                    // стилизованный текст не терял стиль при перерисовке панели.
                    styledBuffer.Append(Wrap(openTags, ch.ToString()));
                    context.UpdateTarget(CreateBodyPanel(new Markup(styledBuffer.ToString())));
                    msPerChar = await DelayAsync(msPerChar, ct);
                }
            }
        });
    }

    private Panel CreateBodyPanel(IRenderable content) => new(content) { Border = _border };

    /// <summary>
    /// Задержка печатной машинки. Отмена токена тихая: при отмене возвращается 0
    /// (задержки отключаются, остаток текста рендерится мгновенно),
    /// <see cref="OperationCanceledException"/> наружу не выходит.
    /// </summary>
    private static async Task<int> DelayAsync(int msPerChar, CancellationToken ct)
    {
        if (msPerChar <= 0)
        {
            return 0;
        }

        try
        {
            await Task.Delay(msPerChar, ct);
            return msPerChar;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
    }

    /// <summary>Дробит текст на markup-теги (<c>[…]</c>) и plain-text-раны.</summary>
    private static IEnumerable<(string Text, bool IsTag)> Tokenize(string text)
    {
        var position = 0;
        foreach (Match match in MarkupTagRegex.Matches(text))
        {
            if (match.Index > position)
            {
                yield return (text[position..match.Index], false);
            }

            yield return (match.Value, true);
            position = match.Index + match.Length;
        }

        if (position < text.Length)
        {
            yield return (text[position..], false);
        }
    }

    private static void UpdateTagStack(List<string> openTags, string tag)
    {
        if (tag.StartsWith("[/]", StringComparison.Ordinal))
        {
            if (openTags.Count > 0)
            {
                openTags.RemoveAt(openTags.Count - 1);
            }
        }
        else
        {
            openTags.Add(tag);
        }
    }

    /// <summary>Оборачивает текст в активные теги (сбалансированно), либо возвращает как есть.</summary>
    private static string Wrap(IReadOnlyList<string> openTags, string text)
    {
        if (openTags.Count == 0)
        {
            return text;
        }

        var builder = new StringBuilder();
        foreach (var tag in openTags)
        {
            builder.Append(tag);
        }

        builder.Append(text);

        for (var i = openTags.Count - 1; i >= 0; i--)
        {
            builder.Append("[/]");
        }

        return builder.ToString();
    }
}
