namespace TextQuestEngine.Core;

/// <summary>
/// Базовый тип команды игрока. Абстрактный — конкретные команды представлены sealed-подтипами.
/// </summary>
public abstract record Command;

/// <summary>Выбор варианта из выживших выборов узла.</summary>
/// <param name="Index">Индекс в списке выживших выборов.</param>
public sealed record Choose(int Index) : Command;

/// <summary>Показать инвентарь.</summary>
public sealed record Inventory : Command;

/// <summary>Осмотреться: ре-рендер текста текущего узла.</summary>
public sealed record Look : Command;

/// <summary>Сохранить игру в слот (без имени — autosave).</summary>
/// <param name="SlotName">Имя слота, либо <c>null</c> для autosave.</param>
public sealed record Save(string? SlotName) : Command;

/// <summary>Загрузить игру из слота.</summary>
/// <param name="SlotName">Имя слота.</param>
public sealed record Load(string SlotName) : Command;

/// <summary>Показать помощь.</summary>
public sealed record Help : Command;

/// <summary>Выйти из игры.</summary>
public sealed record Quit : Command;

/// <summary>Неопознанная команда.</summary>
/// <param name="Text">Текст, введённый игроком.</param>
public sealed record UnknownCommand(string Text) : Command;

/// <summary>Команда, которую движок должен проигнорировать (no-op).</summary>
public sealed record IgnoredCommand : Command;
