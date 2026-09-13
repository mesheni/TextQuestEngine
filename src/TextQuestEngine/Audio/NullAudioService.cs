using TextQuestEngine.Core;

namespace TextQuestEngine.Audio;

/// <summary>
/// No-op реализация <see cref="IAudioService"/>: вне Windows, при выключенном звуке
/// в настройках, при --no-audio или при сбое инициализации аудиоустройства.
/// </summary>
public sealed class NullAudioService : IAudioService
{
    /// <inheritdoc/>
    public void PlayMusic(string filePath, bool loop = true)
    {
    }

    /// <inheritdoc/>
    public void StopMusic()
    {
    }

    /// <inheritdoc/>
    public void PlaySound(string filePath)
    {
    }

    /// <inheritdoc/>
    public void SetMusicVolume(double volume)
    {
    }

    /// <inheritdoc/>
    public void SetSoundVolume(double volume)
    {
    }

    /// <inheritdoc/>
    public void StopAll()
    {
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
