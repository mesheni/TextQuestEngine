using System.Text.Json.Serialization;

namespace TextQuestEngine.Core;

/// <summary>
/// Иммутабельный снимок состояния игры: текущий узел, посещённые узлы, флаги, переменные и инвентарь.
/// Все мутаторы функциональные — возвращают новый экземпляр, исходный не изменяется.
/// Авто-равенство record'ов для членов-коллекций референсное, поэтому структурное сравнение
/// снимков выполняется через <see cref="ValueComparer"/>.
/// </summary>
public sealed record GameState
{
    /// <summary>
    /// Конструктор для System.Text.Json (снимки SaveManager, T8): параметры соответствуют
    /// camelCase-свойствам v1-схемы сохранений.
    /// </summary>
    [JsonConstructor]
    private GameState(
        string currentNodeId,
        IReadOnlyList<string> visited,
        IReadOnlyDictionary<string, bool> flags,
        IReadOnlyDictionary<string, int> vars,
        IReadOnlyList<string> inventory)
    {
        CurrentNodeId = currentNodeId;
        Visited = visited;
        Flags = flags;
        Vars = vars;
        Inventory = inventory;
    }

    /// <summary>Создаёт начальное состояние игры: текущий узел — стартовый, коллекции пусты.</summary>
    /// <param name="startNodeId">Id стартового узла истории.</param>
    public static GameState Initial(string startNodeId)
        => new(
            startNodeId,
            [],
            new Dictionary<string, bool>(StringComparer.Ordinal),
            new Dictionary<string, int>(StringComparer.Ordinal),
            []);

    /// <summary>Id текущего узла, на котором находится игрок.</summary>
    public string CurrentNodeId { get; }

    /// <summary>Посещённые узлы в порядке посещения; без дублей (дедупликация в <see cref="MarkVisited"/>).</summary>
    public IReadOnlyList<string> Visited { get; }

    /// <summary>Флаги состояния: имя флага → значение.</summary>
    public IReadOnlyDictionary<string, bool> Flags { get; }

    /// <summary>Числовые переменные состояния: имя переменной → значение.</summary>
    public IReadOnlyDictionary<string, int> Vars { get; }

    /// <summary>Инвентарь игрока: список предметов.</summary>
    public IReadOnlyList<string> Inventory { get; }

    /// <summary>Возвращает новый экземпляр с добавленным id в список посещённых (без дублей). Текущий узел не меняется.</summary>
    /// <param name="nodeId">Id посещённого узла.</param>
    public GameState MarkVisited(string nodeId)
    {
        if (Visited.Contains(nodeId))
        {
            return this;
        }

        var updated = new List<string>(Visited) { nodeId };
        return new GameState(CurrentNodeId, updated, Flags, Vars, Inventory);
    }

    /// <summary>Возвращает новый экземпляр с установленным флагом. Если значение не изменилось — тот же экземпляр.</summary>
    /// <param name="key">Имя флага.</param>
    /// <param name="value">Новое значение.</param>
    public GameState SetFlag(string key, bool value)
    {
        if (Flags.TryGetValue(key, out var current) && current == value)
        {
            return this;
        }

        var updated = new Dictionary<string, bool>(Flags, StringComparer.Ordinal) { [key] = value };
        return new GameState(CurrentNodeId, Visited, updated, Vars, Inventory);
    }

    /// <summary>Возвращает новый экземпляр с присвоенной переменной. Если значение не изменилось — тот же экземпляр.</summary>
    /// <param name="key">Имя переменной.</param>
    /// <param name="value">Новое значение.</param>
    public GameState SetVar(string key, int value)
    {
        if (Vars.TryGetValue(key, out var current) && current == value)
        {
            return this;
        }

        var updated = new Dictionary<string, int>(Vars, StringComparer.Ordinal) { [key] = value };
        return new GameState(CurrentNodeId, Visited, Flags, updated, Inventory);
    }

    /// <summary>Возвращает новый экземпляр с переменной, увеличенной на дельту (отсутствующая переменная считается нулём).</summary>
    /// <param name="key">Имя переменной.</param>
    /// <param name="delta">Приращение (может быть отрицательным).</param>
    public GameState IncVar(string key, int delta)
    {
        Vars.TryGetValue(key, out var current);
        return SetVar(key, current + delta);
    }

    /// <summary>Возвращает новый экземпляр с добавленным предметом (без дублей). Если предмет уже есть — тот же экземпляр.</summary>
    /// <param name="itemId">Имя предмета.</param>
    public GameState AddItem(string itemId)
    {
        if (Inventory.Contains(itemId))
        {
            return this;
        }

        var updated = new List<string>(Inventory) { itemId };
        return new GameState(CurrentNodeId, Visited, Flags, Vars, updated);
    }

    /// <summary>Возвращает новый экземпляр без указанного предмета. Документированный no-op: если предмет отсутствует — тот же экземпляр.</summary>
    /// <param name="itemId">Имя предмета.</param>
    public GameState RemoveItem(string itemId)
    {
        if (!Inventory.Contains(itemId))
        {
            return this;
        }

        var updated = Inventory
            .Where(item => !string.Equals(item, itemId, StringComparison.Ordinal))
            .ToList();
        return new GameState(CurrentNodeId, Visited, Flags, Vars, updated);
    }

    /// <summary>Возвращает новый экземпляр с изменённым текущим узлом. Посещённость регистрируется отдельно через <see cref="MarkVisited"/>.</summary>
    /// <param name="nodeId">Id узла, в который переходит игра.</param>
    public GameState Goto(string nodeId)
        => new(nodeId, Visited, Flags, Vars, Inventory);

    /// <summary>Возвращает новый экземпляр с массовым обновлением: переданные не-null параметры заменяют соответствующие поля.</summary>
    /// <param name="currentNodeId">Новый текущий узел, либо <c>null</c> — без изменений.</param>
    /// <param name="visited">Новый список посещённых узлов, либо <c>null</c> — без изменений.</param>
    /// <param name="flags">Новый словарь флагов, либо <c>null</c> — без изменений.</param>
    /// <param name="vars">Новый словарь переменных, либо <c>null</c> — без изменений.</param>
    /// <param name="inventory">Новый список инвентаря, либо <c>null</c> — без изменений.</param>
    public GameState With(
        string? currentNodeId = null,
        IReadOnlyList<string>? visited = null,
        IReadOnlyDictionary<string, bool>? flags = null,
        IReadOnlyDictionary<string, int>? vars = null,
        IReadOnlyList<string>? inventory = null)
        => new(
            currentNodeId ?? CurrentNodeId,
            visited ?? Visited,
            flags ?? Flags,
            vars ?? Vars,
            inventory ?? Inventory);

    /// <summary>
    /// Структурный компаратор снимков: <see cref="CurrentNodeId"/> по значению, <see cref="Visited"/> как множества
    /// (порядок не важен), <see cref="Flags"/> и <see cref="Vars"/> по ключу+значению, <see cref="Inventory"/> как последовательность
    /// (порядок важен). Используйте его для всех ассертов снимков/значений в кодбейзе.
    /// </summary>
    public static readonly IEqualityComparer<GameState> ValueComparer = new GameStateValueComparer();

    private sealed class GameStateValueComparer : IEqualityComparer<GameState>
    {
        public bool Equals(GameState? x, GameState? y)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x is null || y is null)
            {
                return false;
            }

            if (!string.Equals(x.CurrentNodeId, y.CurrentNodeId, StringComparison.Ordinal))
            {
                return false;
            }

            if (!x.Visited.ToHashSet().SetEquals(y.Visited.ToHashSet()))
            {
                return false;
            }

            if (!DictionariesEqual(x.Flags, y.Flags))
            {
                return false;
            }

            if (!DictionariesEqual(x.Vars, y.Vars))
            {
                return false;
            }

            return x.Inventory.SequenceEqual(y.Inventory);
        }

        public int GetHashCode(GameState obj)
        {
            var hash = new HashCode();
            hash.Add(obj.CurrentNodeId, StringComparer.Ordinal);

            // Visited сравнивается как множество — хэш не должен зависеть от порядка.
            foreach (var nodeId in obj.Visited.Distinct().OrderBy(id => id, StringComparer.Ordinal))
            {
                hash.Add(nodeId, StringComparer.Ordinal);
            }

            // Словари сравниваются по ключу+значению — сортируем ключи для стабильности хэша.
            foreach (var (key, value) in obj.Flags.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                hash.Add(key, StringComparer.Ordinal);
                hash.Add(value);
            }

            foreach (var (key, value) in obj.Vars.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                hash.Add(key, StringComparer.Ordinal);
                hash.Add(value);
            }

            // Инвентарь сравнивается как последовательность — хэш в порядке следования.
            foreach (var item in obj.Inventory)
            {
                hash.Add(item, StringComparer.Ordinal);
            }

            return hash.ToHashCode();
        }

        private static bool DictionariesEqual<T>(
            IReadOnlyDictionary<string, T> left,
            IReadOnlyDictionary<string, T> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }

            foreach (var (key, value) in left)
            {
                if (!right.TryGetValue(key, out var other) || !EqualityComparer<T>.Default.Equals(value, other))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
