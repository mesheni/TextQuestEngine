using TextQuestEngine.Stories.Model;
using TextQuestEngine.Stories.Script;
using Xunit;

namespace TextQuestEngine.Tests.Stories;

/// <summary>
/// Тесты парсера .story: грамматика узлов/выборов/эффектов/условий, умолчания,
/// сквозная разметка Spectre и ошибки с координатами строка/колонка.
/// </summary>
public class StoryScriptParserTests
{
    private readonly StoryScriptParser _parser = new();

    /// <summary>Полнофункциональный фикс: директивы, тело с абзацами и разметкой, все виды условий и эффектов.</summary>
    private const string FullFixture = """
        story demo-quest "Демо-квест" by "Тестовый Автор"
        start hall

        hall "Зал":
            Первый абзац сцены.
            [bold]Разметка[/] и [[экранирование]] остаются как есть.

            Второй абзац.

            * Осмотреть статую -> statue if lit_lantern and not has old_key
            * Толкнуть статую -> trap:
                fear += 2
                take lantern
            * "Метка, если хочется" -> hall if fear >= 2
            * Через goto в подвал:
                goto cellar
            * Составное -> hall if (fear < 3 or gate) and has key:
                lit_lantern = true
            * Убрать всё -> hall:
                drop lantern
                lit_lantern = false
                fear -= 1

        statue:
            Простая сцена без заголовка.

        trap "Ловушка":
            * Прыгать в статую:
                -> statue
        """;

    [Fact]
    public void Parse_FullFixture_BuildsExpectedDocument()
    {
        var story = _parser.Parse(FullFixture, "demo.story");

        Assert.Equal("demo-quest", story.StringId);
        Assert.Equal("Демо-квест", story.Title);
        Assert.Equal("Тестовый Автор", story.Author);
        Assert.Equal("hall", story.StartNodeId);
        Assert.Equal(["hall", "statue", "trap"], story.Nodes.Keys);
    }

    [Fact]
    public void Parse_Body_JoinsLinesAndParagraphs_KeepsMarkup()
    {
        var story = _parser.Parse(FullFixture, "demo.story");

        const string expected = """
            Первый абзац сцены.
            [bold]Разметка[/] и [[экранирование]] остаются как есть.

            Второй абзац.
            """;
        Assert.Equal(expected, story.Nodes["hall"].Body);
    }

    [Fact]
    public void Parse_Choices_ParsesTargetsConditionsAndEffects()
    {
        var choices = _parser.Parse(FullFixture, "demo.story").Nodes["hall"].Choices;

        // 1: '-> цель if флаг and not has предмет'
        var first = choices[0];
        Assert.Equal("Осмотреть статую", first.Label);
        Assert.Equal("statue", first.TargetNodeId);
        var all = Assert.IsType<All>(first.Condition);
        Assert.IsType<FlagIsSet>(all.Conditions[0]);
        var negation = Assert.IsType<Not>(all.Conditions[1]);
        Assert.Equal(new HasItem("old_key"), negation.Condition);
        Assert.Empty(first.SideEffects);

        // 2: ': блок эффектов' — IncVar и AddItem.
        var second = choices[1];
        Assert.Equal("trap", second.TargetNodeId);
        Assert.Equal(new IncVar("fear", 2), Assert.IsType<IncVar>(second.SideEffects[0]));
        Assert.Equal(new AddItem("lantern"), Assert.IsType<AddItem>(second.SideEffects[1]));

        // 3: метка в кавычках (содержит слово «если»), условие '>=' -> Not(VarLt).
        var third = choices[2];
        Assert.Equal("Метка, если хочется", third.Label);
        Assert.Equal("hall", third.TargetNodeId);
        Assert.Equal(new Not(new VarLt("fear", 2)), third.Condition);

        // 4: цель из эффекта goto.
        var fourth = choices[3];
        Assert.Equal("Через goto в подвал", fourth.Label);
        Assert.Equal("cellar", fourth.TargetNodeId);
        Assert.IsType<Goto>(Assert.Single(fourth.SideEffects));

        // 5: скобки и 'or' в условии, SetFlag(true) в эффектах.
        // Записи с коллекциями не равны по значению через Assert.Equal — разбираем вручную.
        var fifth = choices[4];
        var composite = Assert.IsType<All>(fifth.Condition);
        Assert.Equal(2, composite.Conditions.Count);
        var group = Assert.IsType<Any>(composite.Conditions[0]);
        Assert.Equal(new VarLt("fear", 3), group.Conditions[0]);
        Assert.Equal(new FlagIsSet("gate"), group.Conditions[1]);
        Assert.Equal(new HasItem("key"), composite.Conditions[1]);
        Assert.Equal(new SetFlag("lit_lantern", true), Assert.IsType<SetFlag>(Assert.Single(fifth.SideEffects)));

        // 6: drop, '= false' -> ClearFlag, '-=' -> отрицательный IncVar.
        var sixth = choices[5];
        Assert.Equal(3, sixth.SideEffects.Count);
        Assert.Equal(new RemoveItem("lantern"), Assert.IsType<RemoveItem>(sixth.SideEffects[0]));
        Assert.Equal(new ClearFlag("lit_lantern"), Assert.IsType<ClearFlag>(sixth.SideEffects[1]));
        Assert.Equal(new IncVar("fear", -1), Assert.IsType<IncVar>(sixth.SideEffects[2]));
    }

    [Fact]
    public void Parse_NodeWithoutTitle_DefaultsTitleToId_NodeWithGotoEffectLine()
    {
        var story = _parser.Parse(FullFixture, "demo.story");

        Assert.Equal("statue", story.Nodes["statue"].Title);
        Assert.Equal("Простая сцена без заголовка.", story.Nodes["statue"].Body);
        Assert.Empty(story.Nodes["statue"].Choices);

        // '-> узел' как строка эффекта под выбором задаёт цель без '->' на строке выбора.
        Assert.Equal("statue", story.Nodes["trap"].Choices[0].TargetNodeId);
        Assert.Single(story.Nodes["trap"].Choices[0].SideEffects.OfType<Goto>());
    }

    [Fact]
    public void Parse_WithoutDirectives_DefaultsIdFromFileName_StartFromFirstNode()
    {
        const string source = """
            n1:
                Тело первого узла.
                * Идти -> n2

            n2 "Финал":
                Конец.
            """;

        var story = _parser.Parse(source, "my-quest.story");

        Assert.Equal("my-quest", story.StringId);
        Assert.Equal("my-quest", story.Title);
        Assert.Equal(string.Empty, story.Author);
        Assert.Equal("n1", story.StartNodeId);
        Assert.Equal("n2", story.Nodes["n1"].Choices[0].TargetNodeId);
    }

    [Fact]
    public void Parse_CommentsAndCrlf_AreHandled()
    {
        var source = "# комментарий до истории\r\nstory c \"C\"\r\n\r\n# комментарий между узлами\r\nn1:\r\n    Тело.\r\n    * Ждать -> n1\r\n";
        var story = _parser.Parse(source, "c.story");

        Assert.Equal("c", story.StringId);
        Assert.Equal("Тело.", story.Nodes["n1"].Body);
    }

    // --- Ошибки ---

    [Fact]
    public void Parse_TabIndent_ReportsLineAndColumn()
    {
        var exception = Assert.Throws<StoryScriptException>(
            () => _parser.Parse("n1:\r\n\tТело.", "bad.story"));

        Assert.Equal(2, exception.Line);
        Assert.Equal(1, exception.Column);
        Assert.Contains("пробелы", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ErrorMessages_ContainFileLineColumn()
    {
        var exception = Assert.Throws<StoryScriptException>(
            () => _parser.Parse("что-то непонятное", "bad.story"));

        Assert.StartsWith("bad.story(1,1): ", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_DuplicateNode_ReportsBothLineNumbers()
    {
        const string source = """
            n1:
                Тело.

            n2 "X":
                Тело.

            n1:
                Повтор.
            """;

        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse(source));

        Assert.Equal(7, exception.Line);
        Assert.Contains("уже определён", exception.Message, StringComparison.Ordinal);
        Assert.Contains("строка 1", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ChoiceWithoutTarget_ReportsError()
    {
        const string source = """
            n1:
                * Куда-то
            """;

        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse(source));

        Assert.Contains("выбор без цели", exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, exception.Line);
    }

    [Fact]
    public void Parse_TrailingColonWithoutEffects_ReportsError()
    {
        const string source = """
            n1:
                * В окно -> n2:

            n2 "X":
                Тело.
            """;

        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse(source));

        Assert.Contains("эффектов нет", exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, exception.Line);
    }

    [Fact]
    public void Parse_TextAfterChoices_ReportsError()
    {
        const string source = """
            n1:
                * Ждать -> n1
                Текст после выборов.
            """;

        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse(source));

        Assert.Contains("после выборов", exception.Message, StringComparison.Ordinal);
        Assert.Equal(3, exception.Line);
    }

    [Fact]
    public void Parse_IndentedTextOutsideNode_ReportsError()
    {
        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse("    Вне узла."));

        Assert.Contains("внутри узла", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnknownEffect_ReportsError()
    {
        const string source = """
            n1:
                * Ждать -> n1:
                    полететь вверх
            """;

        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse(source));

        Assert.Contains("неизвестный эффект", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_EmptyConditionAfterIf_ReportsError()
    {
        const string source = """
            n1:
                * Ждать -> n1 if
            """;

        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse(source));

        Assert.Contains("ожидалось условие", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_NoNodes_ReportsError()
    {
        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse("story x \"X\""));

        Assert.Contains("не содержит ни одного узла", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RepeatedDirectives_ReportsError()
    {
        const string withDuplicateStory = """
            story a "A"

            story b "B"

            n1:
            Тело.
            """;
        Assert.Throws<StoryScriptException>(() => _parser.Parse(withDuplicateStory));

        const string withDuplicateStart = """
            start n1

            start n2

            n1:
            Тело.

            n2:
            Тело.
            """;
        Assert.Throws<StoryScriptException>(() => _parser.Parse(withDuplicateStart));
    }

    [Fact]
    public void Parse_ConditionWithStrayEquals_ReportsComparisonHint()
    {
        const string source = """
            n1:
                * Ждать -> n1 if fear = 3
            """;

        var exception = Assert.Throws<StoryScriptException>(() => _parser.Parse(source));

        Assert.Contains("'==' для сравнения", exception.Message, StringComparison.Ordinal);
    }
}
