using System.Text.Json.Serialization;

namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Базовый тип сайд-эффекта выбора: изменение состояния игры при выборе игрока.
/// Абстрактный — конкретные эффекты представлены sealed-подтипами.
/// Применение эффектов реализуется в evaluator'е (отдельная задача), здесь — только модель.
/// Полиморфная сериализация: дискриминатор <c>$type</c> со строковыми значениями подтипов
/// (v1-формат story.json, см. StoryLoader).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(SetFlag), "setFlag")]
[JsonDerivedType(typeof(ClearFlag), "clearFlag")]
[JsonDerivedType(typeof(SetVar), "setVar")]
[JsonDerivedType(typeof(IncVar), "incVar")]
[JsonDerivedType(typeof(AddItem), "addItem")]
[JsonDerivedType(typeof(RemoveItem), "removeItem")]
[JsonDerivedType(typeof(Goto), "goto")]
public abstract record SideEffect;

/// <summary>
/// Эффект «установить флаг»: присваивает флагу указанное булево значение.
/// </summary>
/// <param name="Flag">Имя флага.</param>
/// <param name="Value">Значение, которое принимает флаг.</param>
public sealed record SetFlag(string Flag, bool Value) : SideEffect;

/// <summary>
/// Эффект «снять флаг»: устанавливает флаг в <c>false</c>.
/// </summary>
/// <param name="Flag">Имя флага.</param>
public sealed record ClearFlag(string Flag) : SideEffect;

/// <summary>
/// Эффект «присвоить переменную»: устанавливает переменной указанное значение.
/// </summary>
/// <param name="Var">Имя переменной.</param>
/// <param name="Value">Новое значение.</param>
public sealed record SetVar(string Var, int Value) : SideEffect;

/// <summary>
/// Эффект «изменить переменную»: прибавляет дельту к текущему значению переменной.
/// </summary>
/// <param name="Var">Имя переменной.</param>
/// <param name="Delta">Приращение (может быть отрицательным).</param>
public sealed record IncVar(string Var, int Delta) : SideEffect;

/// <summary>
/// Эффект «добавить предмет»: кладёт предмет в инвентарь игрока.
/// </summary>
/// <param name="Item">Имя предмета.</param>
public sealed record AddItem(string Item) : SideEffect;

/// <summary>
/// Эффект «убрать предмет»: удаляет предмет из инвентаря игрока.
/// </summary>
/// <param name="Item">Имя предмета.</param>
public sealed record RemoveItem(string Item) : SideEffect;

/// <summary>
/// Эффект «перейти»: принудительно перенаправляет игрока в указанный узел,
/// игнорируя целевой узел выбора.
/// </summary>
/// <param name="TargetNodeId">Id узла, в который переходит игра.</param>
public sealed record Goto(string TargetNodeId) : SideEffect;
