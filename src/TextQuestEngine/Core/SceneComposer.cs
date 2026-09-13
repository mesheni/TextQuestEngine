using System.Text;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Core;

/// <summary>Блок готового к рендеру содержимого тела узла.</summary>
public abstract record SceneBlock;

/// <summary>Текстовый блок (абзацы повествования + реплики) с Spectre-markup; печатается печатной машинкой.</summary>
public sealed record SceneText(string Markup) : SceneBlock;

/// <summary>Блок ASCII-арта; отображается мгновенно (поблочно, не посимвольно).</summary>
public sealed record SceneArt(string Ascii) : SceneBlock;

/// <summary>Сцена узла, подготовленная к рендеру: блоки по порядку + тема узла (если задана @theme).</summary>
/// <param name="Blocks">Блоки тела по порядку следования.</param>
/// <param name="ThemeName">Имя темы из @theme-директивы узла; <c>null</c> — тема не меняется (остаётся прежней).</param>
public sealed record ComposedScene(IReadOnlyList<SceneBlock> Blocks, string? ThemeName);

/// <summary>
/// Компоновка сцены узла в готовые к рендеру блоки: абзацы склеиваются через пустую строку,
/// реплики форматируются как «Имя: текст» (имя цветом персонажа), арт разрешается через
/// <see cref="IAssetLocator"/> (нет ассета — текстовая заглушка). Спектр-независим.
/// </summary>
public static class SceneComposer
{
    /// <summary>Акцент по умолчанию (совпадает с историческим стилем заголовков TUI).</summary>
    public const string DefaultAccent = "yellow";

    /// <summary>Компонует сцену узла.</summary>
    /// <param name="node">Узел.</param>
    /// <param name="story">История (для справочника персонажей).</param>
    /// <param name="assets">Локатор ассетов; <c>null</c> — арты рендерятся заглушками.</param>
    /// <param name="isStyleValid">Валидатор Spectre-стилей (инъекция, чтобы Core не зависел от Spectre);
    /// <c>null</c> — цвета персонажей принимаются как есть.</param>
    public static ComposedScene Compose(
        Node node,
        StoryDocument story,
        IAssetLocator? assets,
        Func<string, bool>? isStyleValid = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(story);

        var blocks = new List<SceneBlock>();
        string? themeName = null;
        var text = new StringBuilder();

        void FlushText()
        {
            if (text.Length > 0)
            {
                blocks.Add(new SceneText(text.ToString()));
                text.Clear();
            }
        }

        var scene = node.SceneOrEmpty;
        if (scene.Count == 0)
        {
            // Легаси/JSON-узел: тело целиком одним текстовым блоком.
            if (node.Body.Length > 0)
            {
                blocks.Add(new SceneText(node.Body));
            }

            return new ComposedScene(blocks, null);
        }

        foreach (var element in scene)
        {
            switch (element)
            {
                case Paragraph paragraph:
                    Separate(text);
                    text.Append(paragraph.Text);
                    break;
                case Say say:
                    Separate(text);
                    text.Append(FormatSay(say, story, isStyleValid));
                    break;
                case SceneDirective { Kind: SceneDirectiveKind.Theme } theme:
                    themeName = theme.Argument;
                    break;
                case SceneDirective { Kind: SceneDirectiveKind.Art } art:
                    FlushText();
                    blocks.Add(CreateArtBlock(art.Argument, assets));
                    break;
            }
        }

        FlushText();
        return new ComposedScene(blocks, themeName);
    }

    /// <summary>Разрешает имя темы в Spectre-цвет акцента (неизвестная тема — акцент по умолчанию).</summary>
    public static string ResolveAccent(string? themeName)
        => themeName is not null && SceneThemes.Accents.TryGetValue(themeName, out var accent)
            ? accent ?? DefaultAccent
            : DefaultAccent;

    /// <summary>Реплика: «Имя: текст»; имя — цветом персонажа (невалидный цвет — акцент по умолчанию),
    /// неизвестный спикер — по id (валидатор это отслеживает отдельно).</summary>
    private static string FormatSay(Say say, StoryDocument story, Func<string, bool>? isStyleValid)
    {
        var character = story.FindCharacter(say.SpeakerId);
        var name = character is null ? say.SpeakerId : character.Name;
        var color = character?.Color;
        if (color is not null && isStyleValid is not null && !isStyleValid(color))
        {
            color = null;
        }

        var styledName = $"[{color ?? DefaultAccent} bold]{MarkupSanitizer.Escape(name)}:[/]";
        return $"{styledName} {say.Text}";
    }

    private static SceneBlock CreateArtBlock(string name, IAssetLocator? assets)
    {
        var ascii = assets?.ReadArt(name);
        return ascii is null
            ? new SceneText($"[grey]— арт «{MarkupSanitizer.Escape(name)}» недоступен —[/]")
            : new SceneArt(ascii);
    }

    private static void Separate(StringBuilder text)
    {
        if (text.Length > 0)
        {
            text.Append("\n\n");
        }
    }
}
