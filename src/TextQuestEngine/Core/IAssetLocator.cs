namespace TextQuestEngine.Core;

/// <summary>
/// Локатор ассетов истории: разрешает имена из директив сцены (@music/@sound/@art)
/// в файлы рядом с исходником истории (stories/&lt;Name&gt;/audio/*.wav|mp3, art/*.txt).
/// </summary>
public interface IAssetLocator
{
    /// <summary>Полный путь к аудиофайлу либо <c>null</c>, если файл не найден.</summary>
    string? ResolveAudio(string name);

    /// <summary>Содержимое ASCII-арта либо <c>null</c>, если файл не найден или не читается.</summary>
    string? ReadArt(string name);
}

/// <summary>Файловый локатор ассетов от папки истории.</summary>
public sealed class StoryAssetLocator : IAssetLocator
{
    private static readonly string[] AudioExtensions = [".wav", ".mp3"];

    private readonly string _storyDir;

    public StoryAssetLocator(string storyDir)
    {
        ArgumentException.ThrowIfNullOrEmpty(storyDir);
        _storyDir = storyDir;
    }

    /// <inheritdoc/>
    public string? ResolveAudio(string name)
    {
        foreach (var extension in AudioExtensions)
        {
            var path = Path.Combine(_storyDir, "audio", name + extension);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public string? ReadArt(string name)
    {
        var path = Path.Combine(_storyDir, "art", name + ".txt");
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Нечитаемый арт — то же, что отсутствующий: рендерер покажет заглушку.
            return null;
        }
    }
}
