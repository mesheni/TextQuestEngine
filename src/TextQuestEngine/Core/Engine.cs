using System.Text.Json;
using TextQuestEngine.Input;
using TextQuestEngine.Stories.Evaluator;
using TextQuestEngine.Stories.Model;

namespace TextQuestEngine.Core;

/// <summary>
/// Цикл движка: рендер узла -&gt; фильтрация выживших выборов -&gt; чтение команды -&gt; диспетчеризация.
/// Команды диспетчеризуются инлайн (намеренно без ICommandDispatcher).
/// </summary>
public sealed class Engine : IEngine
{
    private const string AutosaveSlot = "autosave";

    private readonly StoryDocument _story;
    private readonly IRenderer _renderer;
    private readonly IInput _input;
    private readonly ISaveManager? _saveManager;
    private readonly CancellationToken _ct;
    private readonly IConditionEvaluator _conditionEvaluator = new ConditionEvaluator();
    private readonly ISideEffectApplier _sideEffectApplier = new SideEffectApplier();

    /// <summary>Создаёт движок для истории.</summary>
    /// <param name="story">История (node-graph).</param>
    /// <param name="renderer">Рендерер вывода.</param>
    /// <param name="input">Источник команд игрока.</param>
    /// <param name="saveManager">Менеджер сохранений, либо <c>null</c> — сохранения недоступны.</param>
    /// <param name="options">Настройки рендеринга.</param>
    /// <param name="ct">Токен отмены цикла.</param>
    public Engine(
        StoryDocument story,
        IRenderer renderer,
        IInput input,
        ISaveManager? saveManager,
        RendererOptions options,
        CancellationToken ct = default)
    {
        _story = story ?? throw new ArgumentNullException(nameof(story));
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _saveManager = saveManager;
        Options = options ?? throw new ArgumentNullException(nameof(options));
        _ct = ct;
        State = GameState.Initial(story.StartNodeId);
    }

    /// <inheritdoc/>
    public GameState State { get; private set; }

    /// <summary>Настройки рендеринга, переданные движку.</summary>
    public RendererOptions Options { get; }

    /// <inheritdoc/>
    public async Task<EngineResult> RunAsync()
    {
        while (true)
        {
            if (!_story.Nodes.TryGetValue(State.CurrentNodeId, out var node))
            {
                await _renderer.WriteMarkupAsync($"Ошибка: узел '{State.CurrentNodeId}' не найден в истории.", _ct);
                return EngineResult.Error;
            }

            State = State.MarkVisited(State.CurrentNodeId);

            await _renderer.NodePanelAsync(node, State, _ct);

            // Выжившие выборы: условие либо отсутствует, либо выполнено против текущего состояния.
            // KeyNotFoundException — необъявленная переменная в условии (строгий контракт evaluator'а):
            // это авторская ошибка истории, а не краш процесса.
            List<Choice> surviving;
            try
            {
                surviving = node.Choices
                    .Where(choice => choice.Condition is null || _conditionEvaluator.Evaluate(choice.Condition, State))
                    .ToList();
            }
            catch (KeyNotFoundException ex)
            {
                await _renderer.WriteMarkupAsync($"Ошибка истории: {MarkupSanitizer.Escape(ex.Message)}", _ct);
                return EngineResult.Error;
            }

            if (surviving.Count == 0)
            {
                // Экран концовки с титрами; ожидание «продолжить» — внутри рендерера.
                await _renderer.ShowEndingAsync(_story, State, _ct);
                return EngineResult.Finished;
            }

            var command = _input.ReadCommand(surviving, State);
            switch (command)
            {
                case Choose choose when IsValidIndex(choose, surviving.Count):
                    try
                    {
                        State = ApplyChoice(surviving[choose.Index], State);
                    }
                    catch (KeyNotFoundException ex)
                    {
                        // IncVar по необъявленной переменной в эффектах выбора.
                        await _renderer.WriteMarkupAsync($"Ошибка истории: {MarkupSanitizer.Escape(ex.Message)}", _ct);
                        return EngineResult.Error;
                    }

                    break;

                case Choose:
                    // Out-of-range выбор: отклоняется как невалидный, цикл продолжается.
                    await _renderer.WriteMarkupAsync("Неверный выбор.", _ct);
                    break;

                case Save save:
                    await HandleSaveAsync(save);
                    break;

                case Load load:
                    await HandleLoadAsync(load);
                    break;

                case Inventory:
                    await _renderer.WriteMarkupAsync(
                        State.Inventory.Count == 0
                            ? "Инвентарь пуст."
                            : "Инвентарь: " + string.Join(", ", State.Inventory),
                        _ct);
                    break;

                case Look:
                    // Осмотреться: цикл перерисует панель узла на следующей итерации сам —
                    // явного повторного рендера не требуется (иначе панель задваивается).
                    break;

                case Help:
                    // Полная справка: таблица глаголов + легенда хoткеев (T12).
                    await HelpCommand.RenderAsync(_renderer, _ct);
                    break;

                case Quit:
                    return EngineResult.Quit;

                case UnknownCommand unknown:
                    await _renderer.WriteMarkupAsync($"Неизвестная команда: {MarkupSanitizer.Escape(unknown.Text)}", _ct);
                    break;

                case IgnoredCommand:
                    // No-op: цикл продолжается.
                    break;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(command),
                        command.GetType(),
                        $"Неизвестный тип команды: {command.GetType().Name}.");
            }
        }
    }

    /// <summary>Применяет выбор: сайд-эффекты (функционально), отметка посещённости, переход.</summary>
    private GameState ApplyChoice(Choice choice, GameState state)
    {
        foreach (var effect in choice.SideEffects)
        {
            state = _sideEffectApplier.Apply(effect, state);
        }

        // Goto-эффект перенаправляет игрока, игнорируя целевой узел выбора (контракт v1):
        // узел приземления — последний Goto эффекта, либо TargetNodeId. Отмечается посещённым
        // именно узел приземления, а не формальная цель выбора.
        var landedNodeId = choice.SideEffects.OfType<Goto>().LastOrDefault()?.TargetNodeId
            ?? choice.TargetNodeId;

        return state.Goto(landedNodeId).MarkVisited(landedNodeId);
    }

    private async Task HandleSaveAsync(Save save)
    {
        if (_saveManager is null)
        {
            await _renderer.WriteMarkupAsync("Сохранения недоступны.", _ct);
            return;
        }

        var slotName = save.SlotName ?? AutosaveSlot;
        try
        {
            _ = _saveManager.Save(State, slotName);
        }
        catch (ArgumentException)
        {
            await _renderer.WriteMarkupAsync($"Недопустимое имя слота: {MarkupSanitizer.Escape(slotName)}", _ct);
            return;
        }
        catch (IOException)
        {
            await _renderer.WriteMarkupAsync("Не удалось записать файл сохранения.", _ct);
            return;
        }

        // Имя слота вместо абсолютного пути: путь в build-выводе — шум и утечка внутренностей.
        await _renderer.WriteMarkupAsync($"Сохранено: слот '{MarkupSanitizer.Escape(slotName)}'.", _ct);
    }

    private async Task HandleLoadAsync(Load load)
    {
        if (_saveManager is null)
        {
            await _renderer.WriteMarkupAsync("Сохранения недоступны.", _ct);
            return;
        }

        GameState? loaded;
        try
        {
            loaded = _saveManager.Load(load.SlotName);
        }
        catch (FileNotFoundException)
        {
            // SaveManager (T8) бросает FileNotFoundException для несуществующего слота —
            // цикл продолжается, игрок остаётся в текущем состоянии.
            await _renderer.WriteMarkupAsync($"Слот '{MarkupSanitizer.Escape(load.SlotName)}' не найден.", _ct);
            return;
        }
        catch (ArgumentException)
        {
            await _renderer.WriteMarkupAsync($"Недопустимое имя слота: {MarkupSanitizer.Escape(load.SlotName)}", _ct);
            return;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException)
        {
            // Битый JSON, чужой storyId, несовместимая версия схемы, усечённая запись —
            // повреждённый слот не должен ронять процесс.
            await _renderer.WriteMarkupAsync(
                $"Слот '{MarkupSanitizer.Escape(load.SlotName)}' повреждён или несовместим: {MarkupSanitizer.Escape(ex.Message)}",
                _ct);
            return;
        }

        if (loaded is null)
        {
            await _renderer.WriteMarkupAsync($"Слот '{load.SlotName}' не найден.", _ct);
            return;
        }

        State = loaded;
    }

    private static bool IsValidIndex(Choose choose, int survivingCount)
        => choose.Index >= 0 && choose.Index < survivingCount;
}
