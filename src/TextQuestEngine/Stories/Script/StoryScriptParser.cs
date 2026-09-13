using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TextQuestEngine.Stories.Loading;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Stories.Script;

/// <summary>Значимая строка исходника после предобработки.</summary>
/// <param name="Number">Номер строки (с единицы).</param>
/// <param name="Indent">Число ведущих пробелов.</param>
/// <param name="Content">Текст без ведущих пробелов и хвостовых пробелов.</param>
internal readonly record struct SourceLine(int Number, int Indent, string Content);

/// <summary>
/// Парсер сценарного формата .story (грамматика — README «Формат сценариев .story»).
/// Строчный синтаксис со значимыми отступами (только пробелы): узел — заголовок
/// <c>id ["Заголовок"]:</c> в нулевой колонке; тело — строки с отступом до первого выбора;
/// выбор — строка <c>* метка [-&gt; цель] [if условие][:]</c>; эффекты — строки глубже строки выбора.
/// Результат — та же иммутабельная модель <see cref="StoryDocument"/>, что строит JSON-загрузчик.
/// </summary>
public sealed class StoryScriptParser
{
    private const string DefaultFileName = "story.story";

    /// <summary>Идентификатор: буква/подчёркивание в начале, далее буквы, цифры, '_' и '-' (буквы Unicode допустимы).</summary>
    private static readonly Regex IdentRegex = new("^[^\\W\\d][\\w-]*$", RegexOptions.Compiled);

    private readonly string _fileName;
    private readonly List<Node> _nodes = [];
    private readonly Dictionary<string, int> _nodeLineNumbers = new(StringComparer.Ordinal);

    private string? _headerId;
    private string? _headerTitle;
    private string? _headerAuthor;
    private string? _startNodeId;
    private readonly List<Character> _characters = [];
    private readonly Dictionary<string, int> _characterLineNumbers = new(StringComparer.Ordinal);

    // Текущий узел (state machine): заголовок, тело, выборы.
    private string? _nodeId;
    private string? _nodeTitle;
    private readonly List<SceneElement> _scene = [];
    private readonly StringBuilder _paragraph = new();
    private List<Choice> _choices = [];
    private bool _pendingBlank;
    private ChoiceDraft? _choice;
    private int? _choiceIndent;

    // Текущее условие (рекурсивный спуск по токенам).
    private List<ExprToken> _exprTokens = [];
    private int _exprPos;
    private SourceLine _exprLine;
    private int _exprBase;

    public StoryScriptParser()
        : this(DefaultFileName)
    {
    }

    private StoryScriptParser(string fileName)
    {
        _fileName = fileName;
    }

    /// <summary>Разбирает исходник .story в модель истории.</summary>
    /// <param name="source">Содержимое .story-файла.</param>
    /// <param name="fileName">Имя файла для сообщений об ошибках; без него — story.story.</param>
    /// <exception cref="StoryScriptException">Синтаксическая ошибка с координатами места.</exception>
    public StoryDocument Parse(string source, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var name = string.IsNullOrWhiteSpace(fileName) ? _fileName : Path.GetFileName(fileName);
        // Состояние разбора живёт в полях: каждый Parse — на чистом экземпляре.
        return new StoryScriptParser(name).ParseCore(source);
    }

    private StoryDocument ParseCore(string source)
    {
        foreach (var line in TokenizeLines(source))
        {
            if (line.Content.Length == 0)
            {
                // Пустая строка: абзац в теле текущего узла (до выборов), в остальных местах — шум.
                if (_nodeId is not null && _choice is null)
                {
                    _pendingBlank = true;
                }

                continue;
            }

            if (line.Indent == 0)
            {
                ProcessTopLevel(line);
            }
            else
            {
                ProcessNodeLine(line);
            }
        }

        return BuildStory();
    }

    // --- Лексика строк ---

    private IEnumerable<SourceLine> TokenizeLines(string source)
    {
        var raw = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var lines = new List<SourceLine>(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var text = raw[i];
            var indent = 0;
            while (indent < text.Length && text[indent] == ' ')
            {
                indent++;
            }

            if (indent < text.Length && text[indent] == '\t')
            {
                throw Fail(new SourceLine(i + 1, indent, string.Empty), 0, "отступ табом запрещён — используйте пробелы");
            }

            var content = text[indent..].TrimEnd();
            if (content.Length == 0 || content[0] == '#')
            {
                // Пустая строка или комментарий целой строкой: комментарий шумом, пустая — как есть.
                lines.Add(new SourceLine(i + 1, 0, string.Empty));
                continue;
            }

            lines.Add(new SourceLine(i + 1, indent, content));
        }

        return lines;
    }

    // --- Верхний уровень: директивы и заголовки узлов ---

    private void ProcessTopLevel(SourceLine line)
    {
        FinalizeNode();

        var content = line.Content;
        if (content[^1] == ':')
        {
            StartNode(line);
            return;
        }

        var spaceIndex = content.IndexOf(' ');
        var word = spaceIndex < 0 ? content : content[..spaceIndex];
        var rest = spaceIndex < 0 ? string.Empty : content[(spaceIndex + 1)..].Trim();
        switch (word)
        {
            case "story":
                ParseStoryDirective(line, rest);
                break;
            case "character":
                ParseCharacterDirective(line, rest);
                break;
            case "start":
                ParseStartDirective(line, rest);
                break;
            default:
                if (content[0] == '@')
                {
                    throw Fail(line, 0, "директива '@' должна находиться внутри узла (с отступом)");
                }

                throw Fail(line, 0, "ожидалась директива 'story', 'character', 'start' или заголовок узла 'имя \"Заголовок\":'");
        }
    }

    private void ParseStoryDirective(SourceLine line, string rest)
    {
        if (_headerId is not null)
        {
            throw Fail(line, 0, "директива 'story' повторяется");
        }

        int i = 0;
        i = SkipSpaces(rest, i);

        string id;
        if (i < rest.Length && rest[i] == '"')
        {
            (id, i) = ReadQuoted(rest, i, line, "id истории");
        }
        else
        {
            var j = i;
            while (j < rest.Length && IsWordChar(rest[j]))
            {
                j++;
            }

            id = rest[i..j];
            i = j;
            if (id.Length == 0)
            {
                throw Fail(line, 0, "ожидался id истории после 'story'");
            }
        }

        i = SkipSpaces(rest, i);
        if (i >= rest.Length || rest[i] != '"')
        {
            throw Fail(line, 0, "ожидалось название истории в кавычках");
        }

        string title;
        (title, i) = ReadQuoted(rest, i, line, "названии истории");

        var author = string.Empty;
        i = SkipSpaces(rest, i);
        if (i < rest.Length)
        {
            if (IndexOfWholeWord(rest, "by") != i)
            {
                throw Fail(line, 0, "ожидалось 'by \"Автор\"' или конец строки");
            }

            i = SkipSpaces(rest, i + 2);
            if (i >= rest.Length || rest[i] != '"')
            {
                throw Fail(line, 0, "ожидалось имя автора в кавычках после 'by'");
            }

            (author, i) = ReadQuoted(rest, i, line, "имени автора");
            if (SkipSpaces(rest, i) < rest.Length)
            {
                throw Fail(line, 0, "лишний текст после директивы 'story'");
            }
        }

        _headerId = id;
        _headerTitle = title;
        _headerAuthor = author;
    }

    private void ParseCharacterDirective(SourceLine line, string rest)
    {
        var j = 0;
        while (j < rest.Length && IsWordChar(rest[j]))
        {
            j++;
        }

        var id = rest[..j];
        if (!IdentRegex.IsMatch(id))
        {
            throw Fail(line, 0, "ожидался id персонажа после 'character'");
        }

        var i = SkipSpaces(rest, j);
        if (i >= rest.Length || rest[i] != '"')
        {
            throw Fail(line, 0, "ожидалось имя персонажа в кавычках");
        }

        string name;
        (name, i) = ReadQuoted(rest, i, line, "имени персонажа");

        string? color = null;
        i = SkipSpaces(rest, i);
        if (i < rest.Length)
        {
            const string prefix = "color=";
            if (!rest[i..].StartsWith(prefix, StringComparison.Ordinal))
            {
                throw Fail(line, 0, "ожидалось 'color=ЦВЕТ' или конец строки");
            }

            color = rest[(i + prefix.Length)..].Trim();
            if (color.Length == 0 || color.Contains(' '))
            {
                throw Fail(line, i + prefix.Length, "ожидалось имя Spectre-цвета или hex вида #RRGGBB");
            }
        }

        if (!_characterLineNumbers.TryAdd(id, line.Number))
        {
            throw Fail(line, 0, $"персонаж '{id}' уже определён (строка {_characterLineNumbers[id]})");
        }

        _characters.Add(new Character(id, name, color));
    }

    private void ParseStartDirective(SourceLine line, string rest)
    {
        if (_startNodeId is not null)
        {
            throw Fail(line, 0, "директива 'start' повторяется");
        }

        if (!IdentRegex.IsMatch(rest))
        {
            throw Fail(line, 0, "ожидалось имя узла после 'start'");
        }

        _startNodeId = rest;
    }

    private void StartNode(SourceLine line)
    {
        var head = line.Content[..^1].TrimEnd();
        var i = 0;
        while (i < head.Length && IsWordChar(head[i]))
        {
            i++;
        }

        var id = head[..i];
        if (id.Length == 0 || !IdentRegex.IsMatch(id))
        {
            throw Fail(line, 0, "ожидалось имя узла: 'имя [\"Заголовок\"]:'");
        }

        var title = id;
        var rest = head[i..].Trim();
        if (rest.Length > 0)
        {
            if (rest[0] != '"')
            {
                throw Fail(line, i + 1, "ожидалось название узла в кавычках");
            }

            var (value, pos) = ReadQuoted(rest, 0, line, "названии узла");
            if (SkipSpaces(rest, pos) < rest.Length)
            {
                throw Fail(line, 0, "лишний текст после названия узла");
            }

            title = value;
        }

        if (!_nodeLineNumbers.TryAdd(id, line.Number))
        {
            throw Fail(line, 0, $"узел '{id}' уже определён (строка {_nodeLineNumbers[id]})");
        }

        _nodeId = id;
        _nodeTitle = title;
        _scene.Clear();
        _paragraph.Clear();
        _choices = [];
        _pendingBlank = false;
        _choice = null;
        _choiceIndent = null;
    }

    // --- Внутри узла: тело, выборы, эффекты ---

    private void ProcessNodeLine(SourceLine line)
    {
        if (_nodeId is null)
        {
            throw Fail(line, 0, "строки с отступом должны находиться внутри узла");
        }

        if (_choice is not null)
        {
            if (line.Indent > _choiceIndent)
            {
                ParseEffectLine(line);
                return;
            }

            if (line.Indent == _choiceIndent)
            {
                if (line.Content[0] == '*')
                {
                    CloseChoice();
                    StartChoice(line);
                    return;
                }

                throw Fail(line, 0, "после выборов допускаются только выборы '*' или эффекты с большим отступом");
            }

            throw Fail(line, 0, "неожиданный отступ: строка должна быть выбором '*', эффектом или заголовком нового узла");
        }

        if (line.Content[0] == '*')
        {
            StartChoice(line);
            return;
        }

        if (line.Content.StartsWith("->", StringComparison.Ordinal))
        {
            throw Fail(line, 0, "эффект '-> узел' допустим только внутри выбора (с отступом под строкой '*')");
        }

        if (line.Content[0] == '@')
        {
            ParseDirectiveLine(line);
            return;
        }

        AddBodyLine(line.Content);
    }

    private void AddBodyLine(string content)
    {
        if (_pendingBlank && _paragraph.Length > 0)
        {
            FlushParagraph();
        }

        _pendingBlank = false;
        if (_paragraph.Length > 0)
        {
            _paragraph.Append('\n');
        }

        _paragraph.Append(content);
    }

    private void FlushParagraph()
    {
        if (_paragraph.Length == 0)
        {
            return;
        }

        _scene.Add(new Paragraph(_paragraph.ToString()));
        _paragraph.Clear();
    }

    /// <summary>Директива тела узла: <c>@music|@sound|@art|@theme имя</c> или <c>@say id "реплика"</c>.</summary>
    private void ParseDirectiveLine(SourceLine line)
    {
        FlushParagraph();
        _pendingBlank = false;

        var content = line.Content;
        var spaceIndex = content.IndexOf(' ');
        var name = (spaceIndex < 0 ? content[1..] : content[1..spaceIndex]).TrimEnd();
        var rest = spaceIndex < 0 ? string.Empty : content[(spaceIndex + 1)..].Trim();
        switch (name)
        {
            case "music":
                _scene.Add(new SceneDirective(SceneDirectiveKind.Music, ParseDirectiveArg(rest, line, "music", allowStop: true)));
                break;
            case "sound":
                _scene.Add(new SceneDirective(SceneDirectiveKind.Sound, ParseDirectiveArg(rest, line, "sound")));
                break;
            case "art":
                _scene.Add(new SceneDirective(SceneDirectiveKind.Art, ParseDirectiveArg(rest, line, "art")));
                break;
            case "theme":
                _scene.Add(new SceneDirective(SceneDirectiveKind.Theme, ParseDirectiveArg(rest, line, "theme")));
                break;
            case "say":
                ParseSayLine(line, rest);
                break;
            default:
                throw Fail(line, 0, $"неизвестная директива '@{name}' — доступны @music/@sound/@art/@theme/@say");
        }
    }

    private string ParseDirectiveArg(string rest, SourceLine line, string name, bool allowStop = false)
    {
        if (allowStop && rest == "stop")
        {
            return rest;
        }

        if (!IdentRegex.IsMatch(rest))
        {
            var expected = allowStop ? " или 'stop'" : string.Empty;
            throw Fail(line, 0, $"после '@{name}' ожидалось имя ассета{expected}");
        }

        return rest;
    }

    private void ParseSayLine(SourceLine line, string rest)
    {
        var j = 0;
        while (j < rest.Length && IsWordChar(rest[j]))
        {
            j++;
        }

        var speaker = rest[..j];
        if (!IdentRegex.IsMatch(speaker))
        {
            throw Fail(line, 1, "ожидался id персонажа после '@say'");
        }

        var i = SkipSpaces(rest, j);
        if (i >= rest.Length || rest[i] != '"')
        {
            throw Fail(line, 1 + i, "ожидается реплика персонажа в кавычках");
        }

        var (text, pos) = ReadQuoted(rest, i, line, "реплике");
        if (SkipSpaces(rest, pos) < rest.Length)
        {
            throw Fail(line, 1 + pos, "лишний текст после реплики");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            throw Fail(line, 1 + i, "реплика не может быть пустой");
        }

        _scene.Add(new Say(speaker, text));
    }

    private void StartChoice(SourceLine line)
    {
        if (_choice is not null)
        {
            CloseChoice();
        }

        _choiceIndent ??= line.Indent;
        _pendingBlank = false;

        var content = line.Content;
        var i = 1;
        while (i < content.Length && content[i] == ' ')
        {
            i++;
        }

        if (i >= content.Length)
        {
            throw Fail(line, i, "ожидалась метка выбора после '*'");
        }

        var rest = content[i..].TrimEnd();
        var expectsEffects = false;
        if (rest.EndsWith(':'))
        {
            expectsEffects = true;
            rest = rest[..^1].TrimEnd();
        }

        string label;
        string? target = null;
        Condition? condition = null;

        if (rest[0] == '"')
        {
            (label, var pos) = ReadQuoted(rest, 0, line, "метке выбора");
            var tail = rest[pos..].TrimStart();
            (target, condition) = ParseChoiceTail(tail, line);
        }
        else
        {
            var ifIndex = IndexOfWholeWord(rest, "if");
            var head = ifIndex >= 0 ? rest[..ifIndex].TrimEnd() : rest;
            if (head.StartsWith("->", StringComparison.Ordinal))
            {
                throw Fail(line, i + head.IndexOf("->", StringComparison.Ordinal), "ожидалась метка выбора перед '->'");
            }

            var arrow = head.IndexOf(" -> ", StringComparison.Ordinal);
            if (arrow >= 0)
            {
                label = head[..arrow].TrimEnd();
                var targetText = head[(arrow + 4)..].Trim();
                target = ParseTargetIdent(targetText, line);
                if (target is null)
                {
                    throw Fail(line, i + arrow + 4, "ожидалось имя узла после '->'");
                }
            }
            else
            {
                label = head.TrimEnd();
            }

            if (label.Length == 0)
            {
                throw Fail(line, i, "ожидалась метка выбора");
            }

            if (ifIndex >= 0)
            {
                var condText = rest[(ifIndex + 2)..].TrimStart();
                if (condText.Length == 0)
                {
                    throw Fail(line, i + ifIndex + 2, "ожидалось условие после 'if'");
                }

                condition = ParseConditionText(condText, line);
            }
        }

        _choice = new ChoiceDraft(line, label, target, condition, [], expectsEffects);
    }

    /// <summary>Хвост строки выбора после метки в кавычках: '-&gt; цель' и/или 'if условие'.</summary>
    private (string? Target, Condition? Condition) ParseChoiceTail(string tail, SourceLine line)
    {
        string? target = null;
        Condition? condition = null;
        var i = 0;
        if (tail.StartsWith("->", StringComparison.Ordinal))
        {
            i = SkipSpaces(tail, 2);
            var j = i;
            while (j < tail.Length && IsWordChar(tail[j]))
            {
                j++;
            }

            var id = tail[i..j];
            if (!IdentRegex.IsMatch(id))
            {
                throw Fail(line, OffsetOf(line, tail) + i, "ожидалось имя узла после '->'");
            }

            target = id;
            i = SkipSpaces(tail, j);
        }

        if (i < tail.Length)
        {
            if (IndexOfWholeWord(tail, "if") != i)
            {
                throw Fail(line, OffsetOf(line, tail) + i, "неожиданный текст после метки выбора");
            }

            var condText = tail[SkipSpaces(tail, i + 2)..];
            if (condText.Length == 0)
            {
                throw Fail(line, OffsetOf(line, tail) + i + 2, "ожидалось условие после 'if'");
            }

            condition = ParseConditionText(condText, line);
        }

        return (target, condition);
    }

    private void ParseEffectLine(SourceLine line)
    {
        var content = line.Content;
        var draft = _choice!;
        if (content[0] == '*')
        {
            throw Fail(line, 0, "выбор '*' должен быть на том же отступе, что и предыдущие выборы узла");
        }

        if (content[0] == '@')
        {
            throw Fail(line, 0, "директивы '@' допустимы только в теле узла (до выборов)");
        }

        if (content.StartsWith("->", StringComparison.Ordinal))
        {
            var target = content[2..].Trim();
            if (!IdentRegex.IsMatch(target))
            {
                throw Fail(line, 0, "ожидалось имя узла после '->'");
            }

            draft.Effects.Add(new Goto(target));
            return;
        }

        var spaceIndex = content.IndexOf(' ');
        var verb = spaceIndex < 0 ? content : content[..spaceIndex];
        var arg = spaceIndex < 0 ? string.Empty : content[(spaceIndex + 1)..].Trim();
        switch (verb)
        {
            case "take":
                draft.Effects.Add(new AddItem(RequireEffectIdent(arg, line, "take", "предмета")));
                return;
            case "drop":
                draft.Effects.Add(new RemoveItem(RequireEffectIdent(arg, line, "drop", "предмета")));
                return;
            case "goto":
                draft.Effects.Add(new Goto(RequireEffectIdent(arg, line, "goto", "узла")));
                return;
        }

        // Присваивание: 'имя = число', 'имя = true|false', 'имя += N', 'имя -= N'.
        var inc = false;
        var sign = 1;
        var assign = content.IndexOf("+=", StringComparison.Ordinal);
        if (assign >= 0)
        {
            inc = true;
        }
        else
        {
            assign = content.IndexOf("-=", StringComparison.Ordinal);
            if (assign >= 0)
            {
                inc = true;
                sign = -1;
            }
            else
            {
                assign = content.IndexOf('=', StringComparison.Ordinal);
            }
        }

        if (assign < 0)
        {
            throw Fail(line, 0, $"неизвестный эффект '{content}' (ожидались take/drop/goto, '-> узел' или 'имя = значение')");
        }

        var name = content[..assign].Trim();
        if (!IdentRegex.IsMatch(name))
        {
            throw Fail(line, 0, "ожидалось имя переменной или флага слева от '='");
        }

        var valueText = content[(assign + (inc ? 2 : 1))..].Trim();
        if (inc)
        {
            if (!TryParseInt(valueText, out var delta))
            {
                throw Fail(line, assign + 2, "ожидалось число после '+=' / '-='");
            }

            draft.Effects.Add(new IncVar(name, sign * delta));
            return;
        }

        if (valueText == "true")
        {
            draft.Effects.Add(new SetFlag(name, true));
            return;
        }

        if (valueText == "false")
        {
            // По конвенции формата: 'флаг = false' снимает флаг (удаляет ключ), как ClearFlag в JSON.
            draft.Effects.Add(new ClearFlag(name));
            return;
        }

        if (valueText.StartsWith('='))
        {
            throw Fail(line, assign + 1, "сравнение '==' не используется в эффектах — присваивание пишется 'имя = значение'");
        }

        if (!TryParseInt(valueText, out var value))
        {
            throw Fail(line, assign + 1, "ожидалось число или true/false после '='");
        }

        draft.Effects.Add(new SetVar(name, value));
    }

    private void CloseChoice()
    {
        var draft = _choice!;
        if (draft.ExpectsEffects && draft.Effects.Count == 0)
        {
            throw Fail(draft.Line, 0, "':' открывает блок эффектов, но эффектов нет — уберите ':' или добавьте эффекты с отступом");
        }

        var lastGoto = draft.Effects.OfType<Goto>().LastOrDefault();
        if (draft.Target is null && lastGoto is null)
        {
            throw Fail(draft.Line, 0, "выбор без цели: добавьте '-> узел' или эффект '-> узел'");
        }

        _choices.Add(new Choice(draft.Label, draft.Target ?? lastGoto!.TargetNodeId, draft.Condition, draft.Effects));
        _choice = null;
    }

    // --- Сборка документа ---

    private StoryDocument BuildStory()
    {
        FinalizeNode();

        if (_nodes.Count == 0)
        {
            throw new StoryScriptException(1, 1, _fileName, "история не содержит ни одного узла");
        }

        var stringId = _headerId ?? Path.GetFileNameWithoutExtension(_fileName);
        var startNodeId = _startNodeId ?? _nodes[0].Id;
        return new StoryDocument(
            Id: StoryIds.Resolve(stringId),
            Title: _headerTitle ?? stringId,
            Author: _headerAuthor ?? string.Empty,
            StartNodeId: startNodeId,
            Nodes: _nodes.ToDictionary(node => node.Id, node => node, StringComparer.Ordinal),
            StringId: stringId,
            Characters: _characters.Count > 0 ? _characters : null);
    }

    private void FinalizeNode()
    {
        if (_nodeId is null)
        {
            return;
        }

        if (_choice is not null)
        {
            CloseChoice();
        }

        FlushParagraph();
        var body = BuildBody();
        // Узел из одних абзацев (без директив) эквивалентен легаси/JSON-узлу: Scene = null.
        var hasDirectives = _scene.Any(element => element is not Paragraph);
        var scene = hasDirectives ? _scene.ToList() : null;
        _nodes.Add(new Node(_nodeId, _nodeTitle!, body, _choices, scene));
        _nodeId = null;
        _nodeTitle = null;
        _scene.Clear();
        _choices = [];
        _pendingBlank = false;
        _choice = null;
        _choiceIndent = null;
    }

    private string BuildBody()
    {
        var paragraphs = _scene.OfType<Paragraph>().Select(p => p.Text);
        return string.Join("\n\n", paragraphs);
    }

    // --- Условия: токенайзер и рекурсивный спуск ---

    private Condition ParseConditionText(string text, SourceLine line)
    {
        _exprTokens = TokenizeExpr(text, line);
        _exprPos = 0;
        _exprLine = line;
        _exprBase = OffsetOf(line, text);

        var condition = ParseExprOr();
        if (Peek().Kind != ExprKind.End)
        {
            throw FailExpr(Peek(), "лишний текст после условия");
        }

        return condition;
    }

    private List<ExprToken> TokenizeExpr(string text, SourceLine line)
    {
        var tokens = new List<ExprToken>();
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == ' ')
            {
                i++;
                continue;
            }

            var pos = i;
            var c = text[i];
            if (c == '(')
            {
                tokens.Add(new ExprToken(ExprKind.LParen, "(", 0, pos));
                i++;
                continue;
            }

            if (c == ')')
            {
                tokens.Add(new ExprToken(ExprKind.RParen, ")", 0, pos));
                i++;
                continue;
            }

            if (i + 1 < text.Length)
            {
                var two = text.Substring(i, 2);
                if (two is "==" or "!=" or ">=" or "<=")
                {
                    tokens.Add(new ExprToken(ExprKind.Compare, two, 0, pos));
                    i += 2;
                    continue;
                }
            }

            if (c is '>' or '<')
            {
                tokens.Add(new ExprToken(ExprKind.Compare, c.ToString(), 0, pos));
                i++;
                continue;
            }

            if (c == '=')
            {
                throw Fail(line, OffsetOf(line, text) + i, "неизвестный оператор '=' — используйте '==' для сравнения");
            }

            if (char.IsDigit(c) || (c == '-' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                var j = i + 1;
                while (j < text.Length && char.IsDigit(text[j]))
                {
                    j++;
                }

                var number = int.Parse(text[i..j], CultureInfo.InvariantCulture);
                tokens.Add(new ExprToken(ExprKind.Number, text[i..j], number, pos));
                i = j;
                continue;
            }

            if (IsWordChar(c) && !char.IsDigit(c))
            {
                var j = i + 1;
                while (j < text.Length && IsWordChar(text[j]))
                {
                    j++;
                }

                var word = text[i..j];
                var kind = word switch
                {
                    "and" => ExprKind.And,
                    "or" => ExprKind.Or,
                    "not" => ExprKind.Not,
                    "has" => ExprKind.Has,
                    _ => ExprKind.Ident,
                };
                tokens.Add(new ExprToken(kind, word, 0, pos));
                i = j;
                continue;
            }

            throw Fail(line, OffsetOf(line, text) + i, $"неожиданный символ '{c}' в условии");
        }

        tokens.Add(new ExprToken(ExprKind.End, string.Empty, 0, text.Length));
        return tokens;
    }

    private Condition ParseExprOr()
    {
        var first = ParseExprAnd();
        if (Peek().Kind != ExprKind.Or)
        {
            return first;
        }

        var parts = new List<Condition> { first };
        while (Peek().Kind == ExprKind.Or)
        {
            Next();
            parts.Add(ParseExprAnd());
        }

        return new Any(parts);
    }

    private Condition ParseExprAnd()
    {
        var first = ParseExprNot();
        if (Peek().Kind != ExprKind.And)
        {
            return first;
        }

        var parts = new List<Condition> { first };
        while (Peek().Kind == ExprKind.And)
        {
            Next();
            parts.Add(ParseExprNot());
        }

        return new All(parts);
    }

    private Condition ParseExprNot()
    {
        if (Peek().Kind == ExprKind.Not)
        {
            Next();
            return new Not(ParseExprNot());
        }

        return ParseExprAtom();
    }

    private Condition ParseExprAtom()
    {
        var token = Peek();
        switch (token.Kind)
        {
            case ExprKind.LParen:
                Next();
                var grouped = ParseExprOr();
                if (Peek().Kind != ExprKind.RParen)
                {
                    throw FailExpr(Peek(), "ожидалась ')'");
                }

                Next();
                return grouped;
            case ExprKind.Has:
                Next();
                return new HasItem(ExpectExprIdent("ожидалось имя предмета после 'has'"));
            case ExprKind.Ident:
                Next();
                if (Peek().Kind == ExprKind.Compare)
                {
                    var op = Next();
                    var number = ExpectExprNumber($"ожидалось число после '{op.Text}'");
                    return MapComparison(op.Text, token.Text, number);
                }

                return new FlagIsSet(token.Text);
            case ExprKind.End:
                throw FailExpr(token, "ожидалось условие: флаг, 'has предмет' или 'переменная == число'");
            default:
                throw FailExpr(token, $"неожиданный токен '{token.Text}' в условии");
        }
    }

    private Condition MapComparison(string op, string varName, int value) => op switch
    {
        "==" => new VarEq(varName, value),
        ">" => new VarGt(varName, value),
        "<" => new VarLt(varName, value),
        ">=" => new Not(new VarLt(varName, value)),
        "<=" => new Not(new VarGt(varName, value)),
        "!=" => new Not(new VarEq(varName, value)),
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Неизвестный оператор сравнения."),
    };

    private ExprToken Peek() => _exprTokens[_exprPos];

    private ExprToken Next() => _exprTokens[_exprPos++];

    private string ExpectExprIdent(string message)
    {
        if (Peek().Kind != ExprKind.Ident)
        {
            throw FailExpr(Peek(), message);
        }

        return Next().Text;
    }

    private int ExpectExprNumber(string message)
    {
        if (Peek().Kind != ExprKind.Number)
        {
            throw FailExpr(Peek(), message);
        }

        return Next().Number;
    }

    // --- Вспомогательные методы ---

    private StoryScriptException Fail(SourceLine line, int indexInContent, string message)
        => new(line.Number, line.Indent + indexInContent + 1, _fileName, message);

    private StoryScriptException FailExpr(ExprToken token, string message)
        => Fail(_exprLine, _exprBase + token.Pos, message);

    /// <summary>Индекс tail внутри line.Content (tail — суффикс content): для колонок ошибок.</summary>
    private static int OffsetOf(SourceLine line, string tail) => line.Content.Length - tail.Length;

    private (string Value, int Pos) ReadQuoted(string s, int start, SourceLine line, string what)
    {
        var builder = new StringBuilder();
        var i = start + 1;
        while (i < s.Length && s[i] != '"')
        {
            builder.Append(s[i]);
            i++;
        }

        if (i >= s.Length)
        {
            throw Fail(line, start, $"ожидалась закрывающая кавычка в {what}");
        }

        return (builder.ToString(), i + 1);
    }

    private string RequireEffectIdent(string arg, SourceLine line, string verb, string what)
    {
        if (!IdentRegex.IsMatch(arg))
        {
            throw Fail(line, 0, $"после '{verb}' ожидалось имя {what}");
        }

        return arg;
    }

    private string? ParseTargetIdent(string targetText, SourceLine line)
        => IdentRegex.IsMatch(targetText) ? targetText : null;

    private static bool TryParseInt(string text, out int value)
        => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    private static int SkipSpaces(string s, int i)
    {
        while (i < s.Length && s[i] == ' ')
        {
            i++;
        }

        return i;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';

    /// <summary>Индекс первого вхождения слова как целого слова (границы — не буква/цифра/_/-).</summary>
    private static int IndexOfWholeWord(string s, string word)
    {
        for (var i = 0; i + word.Length <= s.Length; i++)
        {
            if (i > 0 && IsWordChar(s[i - 1]))
            {
                continue;
            }

            if (!s[i..].StartsWith(word, StringComparison.Ordinal))
            {
                continue;
            }

            var end = i + word.Length;
            if (end < s.Length && IsWordChar(s[end]))
            {
                continue;
            }

            return i;
        }

        return -1;
    }

    private sealed record ChoiceDraft(
        SourceLine Line,
        string Label,
        string? Target,
        Condition? Condition,
        List<SideEffect> Effects,
        bool ExpectsEffects);

    private sealed record ExprToken(ExprKind Kind, string Text, int Number, int Pos);

    private enum ExprKind
    {
        Ident,
        Number,
        LParen,
        RParen,
        Compare,
        And,
        Or,
        Not,
        Has,
        End,
    }
}
