using System;
using System.IO;
using System.Linq;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;

namespace ClaudeUsageTaskbar.Tests.Services;

public class UsageCacheTests : IDisposable
{
    private readonly string _tempDir;
    private readonly UsageCache _cache;

    public UsageCacheTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"claude-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _cache = new UsageCache(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    [Fact]
    public void GetLatest_WhenEmpty_ReturnsNull()
    {
        Assert.Null(_cache.GetLatest());
    }

    [Fact]
    public void Save_ThenGetLatest_ReturnsSnapshot()
    {
        var snapshot = new UsageSnapshot
        {
            SessionUtilization = 0.72,
            DailyUtilization = 0.45,
            TierName = "Pro",
        };

        _cache.Save(snapshot);
        var latest = _cache.GetLatest();

        Assert.NotNull(latest);
        Assert.Equal(0.72, latest!.SessionUtilization);
        Assert.Equal("Pro", latest.TierName);
    }

    [Fact]
    public void GetHistory_Returns7DaysMax()
    {
        for (int i = 0; i < 10; i++)
        {
            _cache.Save(new UsageSnapshot
            {
                SessionUtilization = i * 0.1,
                Timestamp = DateTimeOffset.UtcNow.AddDays(-i),
            });
        }

        var history = _cache.GetHistory();
        Assert.True(history.All(h => h.Timestamp >= DateTimeOffset.UtcNow.AddDays(-7).AddMinutes(-1)));
    }

    [Fact]
    public void Save_PrunesEntriesOlderThan7Days()
    {
        _cache.Save(new UsageSnapshot
        {
            SessionUtilization = 0.1,
            Timestamp = DateTimeOffset.UtcNow.AddDays(-10),
        });
        _cache.Save(new UsageSnapshot
        {
            SessionUtilization = 0.9,
            Timestamp = DateTimeOffset.UtcNow,
        });

        var history = _cache.GetHistory();
        Assert.Single(history);
        Assert.Equal(0.9, history[0].SessionUtilization);
    }
}
