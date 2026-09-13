namespace TextQuestEngine.Core;

/// <summary>
/// Абстракция воспроизведения звука и музыки. Реализация — NAudioAudioService (Windows);
/// вне Windows или при недоступном аудиоустройстве — NullAudioService (тихий no-op).
/// Пути — полные, разрешаются до вызова (см. IAssetLocator).
/// </summary>
public interface IAudioService : IDisposable
{
    /// <summary>Играет музыкальный трек; заменяет текущий. <paramref name="loop"/> — зациклить.</summary>
    void PlayMusic(string filePath, bool loop = true);

    /// <summary>Останавливает музыку (разовые звуки не трогает).</summary>
    void StopMusic();

    /// <summary>Играет разовый звуковой эффект (поверх текущей музыки).</summary>
    void PlaySound(string filePath);

    /// <summary>Громкость музыки, 0..1 (применяется и к уже играющему треку).</summary>
    void SetMusicVolume(double volume);

    /// <summary>Громкость разовых звуков, 0..1.</summary>
    void SetSoundVolume(double volume);

    /// <summary>Останавливает всё воспроизведение.</summary>
    void StopAll();
}
