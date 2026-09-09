namespace TextQuestEngine.Core;

/// <summary>Хранилище пользовательских настроек движка.</summary>
public interface ISettingsStore
{
    /// <summary>Загружает настройки; отсутствующий или повреждённый файл — настройки по умолчанию.</summary>
    EngineSettings Load();

    /// <summary>Сохраняет настройки.</summary>
    void Save(EngineSettings settings);
}
