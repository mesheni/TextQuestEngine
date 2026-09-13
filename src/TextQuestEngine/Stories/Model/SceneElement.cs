namespace TextQuestEngine.Stories.Model;

/// <summary>
/// Элемент сцены узла: упорядоченный фрагмент представления узла.
/// Сцена собирается из абзацев текста, реплик персонажей и презентационных директив
/// (музыка/звук/арт/тема) в порядке их следования в .story.
/// Узел без сцены рендерится по прежнему — по <see cref="Node.Body"/>.
/// </summary>
public abstract record SceneElement;

/// <summary>
/// Абзац повествования: обычный текст узла (с markup-разметкой).
/// </summary>
/// <param name="Text">Текст абзаца.</param>
public sealed record Paragraph(string Text) : SceneElement;

/// <summary>
/// Реплика персонажа: «Имя: текст», имя отображается цветом персонажа.
/// </summary>
/// <param name="SpeakerId">Id персонажа (см. <see cref="StoryDocument.Characters"/>).</param>
/// <param name="Text">Текст реплики (с markup-разметкой).</param>
public sealed record Say(string SpeakerId, string Text) : SceneElement;

/// <summary>Вид презентационной директивы сцены.</summary>
public enum SceneDirectiveKind
{
    /// <summary>Зацикленная музыка (играет до замены или <c>stop</c>).</summary>
    Music,

    /// <summary>Однократный звуковой эффект.</summary>
    Sound,

    /// <summary>Блок ASCII-арта, рисуемый на месте директивы.</summary>
    Art,

    /// <summary>Цветовая тема сцены (акцент рамок/заголовка), действует до смены.</summary>
    Theme,
}

/// <summary>
/// Презентационная директива сцены. Для <see cref="SceneDirectiveKind.Music"/> аргумент
/// <c>stop</c> останавливает текущую музыку; <see cref="SceneDirectiveKind.Theme"/> со
/// значением <c>default</c> возвращает тему по умолчанию.
/// </summary>
/// <param name="Kind">Вид директивы.</param>
/// <param name="Argument">Имя ассета/темы либо служебное значение (<c>stop</c>).</param>
public sealed record SceneDirective(SceneDirectiveKind Kind, string Argument) : SceneElement;
