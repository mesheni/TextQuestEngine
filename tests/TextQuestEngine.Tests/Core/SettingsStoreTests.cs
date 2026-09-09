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
            var settings = new EngineSettings(TypewriterMsPerChar: 3, PanelBorderStyle: TextQuestEngine.Core.PanelBorderStyle.Heavy);

            store.Save(settings);
            var loaded = store.Load();

            Assert.Equal(settings, loaded);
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
