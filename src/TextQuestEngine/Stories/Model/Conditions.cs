using System.Text.Json.Serialization;

namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Базовый тип условия доступности выбора.
/// Абстрактный — конкретные условия представлены sealed-подтипами.
/// Оценка условий реализуется в evaluator'е (отдельная задача), здесь — только модель.
/// Полиморфная сериализация: дискриминатор <c>$type</c> со строковыми значениями подтипов
/// (v1-формат story.json, см. StoryLoader).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(FlagIsSet), "flagIsSet")]
[JsonDerivedType(typeof(VarEq), "varEq")]
[JsonDerivedType(typeof(VarGt), "varGt")]
[JsonDerivedType(typeof(VarLt), "varLt")]
[JsonDerivedType(typeof(HasItem), "hasItem")]
[JsonDerivedType(typeof(All), "all")]
[JsonDerivedType(typeof(Any), "any")]
[JsonDerivedType(typeof(Not), "not")]
public abstract record Condition;

/// <summary>
/// Составное условие «И»: истинно, когда истинны все вложенные условия
/// (пустой список считается истинным).
/// </summary>
/// <param name="Conditions">Вложенные условия; вложенность произвольной глубины.</param>
public sealed record All(IReadOnlyList<Condition> Conditions) : Condition;

/// <summary>
/// Составное условие «ИЛИ»: истинно, когда истинно хотя бы одно вложенное условие
/// (пустой список считается ложным).
/// </summary>
/// <param name="Conditions">Вложенные условия; вложенность произвольной глубины.</param>
public sealed record Any(IReadOnlyList<Condition> Conditions) : Condition;

/// <summary>
/// Составное условие «НЕ»: отрицание вложенного условия.
/// </summary>
/// <param name="Condition">Отрицаемое условие.</param>
public sealed record Not(Condition Condition) : Condition;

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
