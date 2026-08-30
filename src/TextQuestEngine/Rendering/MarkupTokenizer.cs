namespace TextQuestEngine.Rendering;

/// <summary>
/// Дробит Spectre markup на теги (<c>[…]</c>) и plain-text-раны. Скобки экранируются
/// удвоением по конвенции Spectre: <c>[[</c> и <c>]]</c> — литеральные '[' и ']',
/// а не теги (регексп <c>\[[^\]]+\]</c> ошибочно принимал <c>[[bold]</c> за тег).
/// Также владеет стеком открытых тегов и оборачиванием текста в активные теги.
/// </summary>
internal static class MarkupTokenizer
{
    /// <summary>Сегмент текста: тег markup либо видимый текст (возможно, литеральная скобка).</summary>
    public readonly record struct Segment(string Text, bool IsTag);

    /// <summary>Разбивает markup-строку на теги и видимые раны.</summary>
    public static IEnumerable<Segment> Tokenize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var plainStart = -1;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch != '[' && ch != ']')
            {
                plainStart = plainStart < 0 ? i : plainStart;
                continue;
            }

            var isEscaped = i + 1 < text.Length && text[i + 1] == ch;
            if (ch == ']' && !isEscaped)
            {
                // Одиночная ']' вне тега — не спецсимвол тега, остаётся в plain-ране.
                plainStart = plainStart < 0 ? i : plainStart;
                continue;
            }

            if (plainStart >= 0)
            {
                yield return new Segment(text[plainStart..i], IsTag: false);
                plainStart = -1;
            }

            if (isEscaped)
            {
                // "[[" или "]]" — литеральная скобка.
                yield return new Segment(ch.ToString(), IsTag: false);
                i++;
                continue;
            }

            // Открывающая '[': тег тянется до ближайшей ']'.
            var close = text.IndexOf(']', i + 1);
            if (close < 0)
            {
                // Незакрытый тег: остаток отдаём как текст — валидация Markup бросит сама.
                yield return new Segment(text[i..], IsTag: false);
                yield break;
            }

            yield return new Segment(text[i..(close + 1)], IsTag: true);
            i = close;
        }

        if (plainStart >= 0)
        {
            yield return new Segment(text[plainStart..], IsTag: false);
        }
    }

    /// <summary>Обновляет стек открытых тегов по встреченному тегу (<c>[/]</c> закрывает последний).</summary>
    public static void UpdateTagStack(List<string> openTags, string tag)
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
    public static string Wrap(IReadOnlyList<string> openTags, string text)
    {
        if (openTags.Count == 0)
        {
            return text;
        }

        var builder = new System.Text.StringBuilder();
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
