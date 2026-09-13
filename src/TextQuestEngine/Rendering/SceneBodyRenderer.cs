using Spectre.Console;
using Spectre.Console.Rendering;
using TextQuestEngine.Core;

namespace TextQuestEngine.Rendering;

/// <summary>
/// Сборка тела узла из блоков сцены (<see cref="SceneBlock"/>) в Spectre-рендерабельную
/// композицию. Общая для обоих рендереров (TUI-шелл и потоковый). Прогресс анимации:
/// <paramref name="progress"/> — число полностью показанных блоков, <paramref name="partialMarkup"/>
/// — недопечатанный текущий текстовый блок.
/// </summary>
internal static class SceneBodyRenderer
{
    public static IRenderable Build(
        IReadOnlyList<SceneBlock> blocks,
        int progress,
        string partialMarkup,
        BoxBorder border,
        Style? accent)
    {
        var parts = new List<IRenderable>();
        for (var i = 0; i < blocks.Count; i++)
        {
            switch (blocks[i])
            {
                case SceneText text when i < progress:
                    parts.Add(new Markup(text.Markup));
                    break;
                case SceneText when i == progress:
                    parts.Add(new Markup(partialMarkup));
                    break;
                case SceneArt art when i < progress:
                    parts.Add(CreateArtPanel(art.Ascii, border, accent));
                    break;
            }
        }

        return parts.Count switch
        {
            0 => new Markup(string.Empty),
            1 => parts[0],
            _ => new Rows([.. parts]),
        };
    }

    /// <summary>Панель ASCII-арта (без CanvasImage — только текст), рамка в цвете темы.</summary>
    public static Panel CreateArtPanel(string ascii, BoxBorder border, Style? accent) => new(new Text(ascii))
    {
        Border = border,
        BorderStyle = accent,
        Header = new PanelHeader("art"),
    };

    public static Panel CreateBodyPanel(IRenderable content, BoxBorder border, Style? accent) => new(content)
    {
        Border = border,
        BorderStyle = accent,
        Expand = true,
    };
}
