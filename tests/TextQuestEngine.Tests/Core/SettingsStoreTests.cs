using TextQuestEngine.Core;
using Xunit;

namespace TextQuestEngine.Tests.Core;

/// <summary>
/// Тесты хранилища настроек: round-trip, отсутствующий/битый файл — дефолты,
/// NullSettingsStore не сохраняет.
/// </summary>
public class SettingsStoreTests
{
    [Fact]
    public void JsonSettingsStore_SaveThenLoad_RoundTripsSettings()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tqe-settings-{Guid.NewGuid():N}.json");
        try
        {
            var store = new JsonSettingsStore(path);
            var settings = new EngineSettings(
                TypewriterMsPerChar: 3,
                PanelBorderStyle: TextQuestEngine.Core.PanelBorderStyle.Heavy,
                AudioEnabled: false,
                MusicVolume: 45,
                SoundVolume: 100);

            store.Save(settings);
            var loaded = store.Load();

            Assert.Equal(settings, loaded);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Старый settings.json без аудио-полей: недостающие поля — дефолты (не сбой).</summary>
    [Fact]
    public void JsonSettingsStore_LegacyFileWithoutAudioFields_FillsDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tqe-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{"typewriterMsPerChar": 6}""");

            var loaded = new JsonSettingsStore(path).Load();

            Assert.Equal(6, loaded.TypewriterMsPerChar);
            Assert.True(loaded.AudioEnabled);
            Assert.Equal(70, loaded.MusicVolume);
            Assert.Equal(80, loaded.SoundVolume);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void JsonSettingsStore_MissingFile_ReturnsDefaults()
    {
        var store = new JsonSettingsStore(Path.Combine(Path.GetTempPath(), $"tqe-settings-{Guid.NewGuid():N}.json"));

        Assert.Equal(new EngineSettings(), store.Load());
    }

    [Fact]
    public void JsonSettingsStore_CorruptFile_ReturnsDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tqe-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{ not valid json");

            Assert.Equal(new EngineSettings(), new JsonSettingsStore(path).Load());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NullSettingsStore_SaveIsNoOp_AndLoadReturnsDefaults()
    {
        var store = new NullSettingsStore();

        store.Save(new EngineSettings(TypewriterMsPerChar: 0));

        Assert.Equal(new EngineSettings(), store.Load());
    }
}
