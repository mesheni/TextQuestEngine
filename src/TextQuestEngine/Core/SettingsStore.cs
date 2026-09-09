using System.Text.Json;

namespace TextQuestEngine.Core;

/// <summary>JSON-хранилище настроек (settings.json, camelCase).</summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _path;

    /// <summary>Создаёт хранилище по пути файла.</summary>
    /// <param name="path">Путь к settings.json.</param>
    public JsonSettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _path = path;
    }

    /// <inheritdoc/>
    public EngineSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return new EngineSettings();
            }

            return JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(_path), Options)
                   ?? new EngineSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Битый/недоступный файл не должен мешать запуску — играем с дефолтами.
            return new EngineSettings();
        }
    }

    /// <inheritdoc/>
    public void Save(EngineSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, Options));
    }
}

/// <summary>Хранилище без сохранения: всегда настройки по умолчанию, изменения теряются
/// (фолбэк и тесты).</summary>
public sealed class NullSettingsStore : ISettingsStore
{
    /// <inheritdoc/>
    public EngineSettings Load() => new();

    /// <inheritdoc/>
    public void Save(EngineSettings settings)
    {
    }
}
