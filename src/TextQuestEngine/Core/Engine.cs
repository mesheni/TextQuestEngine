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
            var surviving = node.Choices
                .Where(choice => choice.Condition is null || _conditionEvaluator.Evaluate(choice.Condition, State))
                .ToList();

            if (surviving.Count == 0)
            {
                await _renderer.RuleAsync("- END -", _ct);
                return EngineResult.Finished;
            }

            var command = _input.ReadCommand(surviving, State);
            switch (command)
            {
                case Choose choose when IsValidIndex(choose, surviving.Count):
                    State = ApplyChoice(surviving[choose.Index], State);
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
                    await _renderer.NodePanelAsync(node, State, _ct);
                    break;

                case Help:
                    await _renderer.WriteMarkupAsync(
                        "Команды: выбор варианта — цифры/стрелки; i — инвентарь; l — осмотреться; s — сохранить; q — выйти.",
                        _ct);
                    break;

                case Quit:
                    return EngineResult.Quit;

                case UnknownCommand unknown:
                    await _renderer.WriteMarkupAsync($"Неизвестная команда: {unknown.Text}", _ct);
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

        return state.MarkVisited(choice.TargetNodeId).Goto(choice.TargetNodeId);
    }

    private async Task HandleSaveAsync(Save save)
    {
        if (_saveManager is null)
        {
            await _renderer.WriteMarkupAsync("Сохранения недоступны.", _ct);
            return;
        }

        var slotName = save.SlotName ?? AutosaveSlot;
        var savedTo = _saveManager.Save(State, slotName);
        await _renderer.WriteMarkupAsync($"Сохранено: {savedTo}", _ct);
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
            await _renderer.WriteMarkupAsync($"Слот '{load.SlotName}' не найден.", _ct);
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
