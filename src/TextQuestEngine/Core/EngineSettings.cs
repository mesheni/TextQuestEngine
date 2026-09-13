namespace TextQuestEngine.Core;

/// <summary>
/// Пользовательские настройки движка (хранятся в settings.json). Это сохраняемые
/// предпочтения; <see cref="RendererOptions"/> — параметры конкретной сессии.
/// CLI-флаги (<c>--no-typewriter</c>, <c>--no-audio</c>) перекрывают настройки на время запуска, файл не меняют.
/// </summary>
/// <param name="TypewriterMsPerChar">Задержка печатной машинки, мс на символ (0 — выключена).</param>
/// <param name="PanelBorderStyle">Стиль рамки панелей.</param>
/// <param name="AudioEnabled">Воспроизведение звука и музыки включено.</param>
/// <param name="MusicVolume">Громкость музыки, 0..100.</param>
/// <param name="SoundVolume">Громкость звуковых эффектов, 0..100.</param>
public sealed record EngineSettings(
    int TypewriterMsPerChar = 12,
    PanelBorderStyle PanelBorderStyle = PanelBorderStyle.Rounded,
    bool AudioEnabled = true,
    int MusicVolume = 70,
    int SoundVolume = 80);
