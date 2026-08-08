namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Базовый тип условия доступности выбора.
/// Абстрактный — конкретные условия представлены sealed-подтипами.
/// Оценка условий реализуется в evaluator'е (отдельная задача), здесь — только модель.
/// </summary>
public abstract record Condition;

/// <summary>
/// Условие «флаг установлен»: выбор доступен, если флаг со значением <c>true</c> установлен в состоянии игры.
/// Для гейтинга по отсутствию флага автор размещает <see cref="FlagIsSet"/> на противоположном выборе.
/// </summary>
/// <param name="Flag">Имя флага.</param>
public sealed record FlagIsSet(string Flag) : Condition;

/// <summary>
/// Условие «переменная равна значению».
/// </summary>
/// <param name="Var">Имя переменной.</param>
/// <param name="Value">Ожидаемое значение.</param>
public sealed record VarEq(string Var, int Value) : Condition;

/// <summary>
/// Условие «переменная больше значения».
/// </summary>
/// <param name="Var">Имя переменной.</param>
/// <param name="Value">Пороговое значение (строго меньше значения переменной).</param>
public sealed record VarGt(string Var, int Value) : Condition;

/// <summary>
/// Условие «переменная меньше значения».
/// </summary>
/// <param name="Var">Имя переменной.</param>
/// <param name="Value">Пороговое значение (строго больше значения переменной).</param>
public sealed record VarLt(string Var, int Value) : Condition;

/// <summary>
/// Условие «предмет есть в инвентаре».
/// </summary>
/// <param name="Item">Имя предмета.</param>
public sealed record HasItem(string Item) : Condition;
