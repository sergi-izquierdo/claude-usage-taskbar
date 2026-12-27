using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;

namespace ClaudeUsageTaskbar.Tests.Services;

public class UsageCacheCompressionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"claude-test-{Guid.NewGuid():N}");
    private readonly DateTimeOffset _t0 = DateTimeOffset.UtcNow.AddHours(-3);

    public UsageCacheCompressionTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
    }

    private UsageSnapshot Snap(int minute, double weekly, bool hasSession = true) => new()
    {
        DailyUtilization = weekly,
        HasSessionLimit = hasSession,
        Timestamp = _t0.AddMinutes(minute),
    };

    [Fact]
    public void FlatRun_IsKeptAsStartAndEndOnly()
    {
        var cache = new UsageCache(_tempDir);
        for (var m = 0; m < 60; m++)
            cache.Save(Snap(m, 0.62));

        var history = cache.GetHistory();
        Assert.Equal(2, history.Count);
        Assert.Equal(_t0, history[0].Timestamp);
        Assert.Equal(_t0.AddMinutes(59), history[1].Timestamp);
    }

    [Fact]
    public void ValueChange_StartsANewRun()
    {
        var cache = new UsageCache(_tempDir);
        for (var m = 0; m < 10; m++) cache.Save(Snap(m, 0.62));
        for (var m = 10; m < 20; m++) cache.Save(Snap(m, 0.63));

        var values = cache.GetHistory().Select(s => s.DailyUtilization).ToList();
        Assert.Equal(new[] { 0.62, 0.62, 0.63, 0.63 }, values);
    }

    [Fact]
    public void LimitFlagChange_IsNotMerged()
    {
        var cache = new UsageCache(_tempDir);
        cache.Save(Snap(0, 0.5));
        cache.Save(Snap(1, 0.5));
        cache.Save(Snap(2, 0.5, hasSession: false));

        Assert.Equal(3, cache.GetHistory().Count);
    }

    [Fact]
    public void LongGap_IsNotBridged()
    {
        var cache = new UsageCache(_tempDir);
        cache.Save(Snap(0, 0.5));
        cache.Save(Snap(1, 0.5));
        cache.Save(Snap(120, 0.5)); // app was off for two hours

        Assert.Equal(3, cache.GetHistory().Count);
    }

    [Fact]
    public void History_PersistsAcrossInstances()
    {
        var first = new UsageCache(_tempDir);
        first.Save(Snap(0, 0.1));
        first.Save(Snap(1, 0.2));

        var second = new UsageCache(_tempDir);
        Assert.Equal(2, second.GetHistory().Count);
        Assert.Equal(0.2, second.GetLatest()!.DailyUtilization);
    }

    [Fact]
    public void UncompressedLegacyFile_IsCompactedOnLoad()
    {
        var legacy = Enumerable.Range(0, 100).Select(m => Snap(m, 0.62)).ToList();
        File.WriteAllText(Path.Combine(_tempDir, "usage-history.json"),
            JsonSerializer.Serialize(legacy, new JsonSerializerOptions { WriteIndented = true }));

        var history = new UsageCache(_tempDir).GetHistory();

        Assert.Equal(2, history.Count);
        Assert.Equal(_t0.AddMinutes(99), history[^1].Timestamp);
    }

    [Fact]
    public void GetHistory_ReturnsACopy()
    {
        var cache = new UsageCache(_tempDir);
        cache.Save(Snap(0, 0.1));
        var snapshot = cache.GetHistory();

        cache.Save(Snap(1, 0.9));

        Assert.Single(snapshot);
    }
}
