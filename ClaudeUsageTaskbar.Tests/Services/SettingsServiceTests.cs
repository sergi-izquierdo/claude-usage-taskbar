using System.IO;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;

namespace ClaudeUsageTaskbar.Tests.Services;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SettingsService _service;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"claude-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _service = new SettingsService(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    [Fact]
    public void Load_WhenNoFile_ReturnsDefaults()
    {
        var settings = _service.Load();
        Assert.True(settings.CompactMode);
        Assert.Equal(60, settings.PollIntervalSeconds);
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        var settings = new AppSettings
        {
            CompactMode = false,
            PollIntervalSeconds = 30,
            StartOnLogin = true,
            AlwaysOnTop = true,
            Theme = ThemeMode.Dark,
        };

        _service.Save(settings);
        var loaded = _service.Load();

        Assert.False(loaded.CompactMode);
        Assert.Equal(30, loaded.PollIntervalSeconds);
        Assert.True(loaded.StartOnLogin);
        Assert.True(loaded.AlwaysOnTop);
        Assert.Equal(ThemeMode.Dark, loaded.Theme);
    }

    [Fact]
    public void Load_WhenFileCorrupt_ReturnsDefaults()
    {
        File.WriteAllText(Path.Combine(_tempDir, "settings.json"), "not json{{{");
        var settings = _service.Load();
        Assert.True(settings.CompactMode);
    }
}
