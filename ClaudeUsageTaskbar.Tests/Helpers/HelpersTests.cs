using System;
using System.IO;
using System.Linq;
using ClaudeUsageTaskbar.Helpers;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Tests.Helpers;

public class TimeFormatTests
{
    [Theory]
    [InlineData(0, 0, 0, 30, "<1m")]
    [InlineData(0, 0, 12, 0, "12m")]
    [InlineData(0, 2, 13, 0, "2h 13m")]
    [InlineData(3, 4, 59, 0, "3d 4h")]
    public void Duration_IsCompact(int d, int h, int m, int s, string expected)
    {
        Assert.Equal(expected, TimeFormat.Duration(new TimeSpan(d, h, m, s)));
    }

    [Fact]
    public void Duration_NegativeIsClampedToZero()
    {
        Assert.Equal("<1m", TimeFormat.Duration(TimeSpan.FromMinutes(-5)));
    }

    [Theory]
    [InlineData(20, "just now")]
    [InlineData(5 * 60, "5m ago")]
    [InlineData(3 * 3600 + 120, "3h ago")]
    [InlineData(2 * 86400, "2d ago")]
    public void Ago_IsRelative(int seconds, string expected)
    {
        Assert.Equal(expected, TimeFormat.Ago(TimeSpan.FromSeconds(seconds)));
    }
}

public class RotatingLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"claude-log-{Guid.NewGuid():N}");
    private string LogPath => Path.Combine(_dir, "debug.log");
    private string OldPath => Path.Combine(_dir, "debug.old.log");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Write_AppendsLines()
    {
        var log = new RotatingLog(LogPath, 10_000);
        log.Write("one");
        log.Write("two");

        var lines = File.ReadAllLines(LogPath);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith("one", lines[0]);
    }

    [Fact]
    public void Write_RotatesWhenOverLimit()
    {
        var log = new RotatingLog(LogPath, 200);
        for (var i = 0; i < 20; i++) log.Write($"line {i} padding padding");

        Assert.True(File.Exists(OldPath));
        Assert.True(new FileInfo(LogPath).Length < 200 + 64);
        Assert.True(new FileInfo(OldPath).Length < 400);
    }

    [Fact]
    public void Write_HugeLegacyLog_KeepsOnlyTheTail()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(LogPath, new string('x', 5000) + "TAIL");

        new RotatingLog(LogPath, 100).Write("fresh");

        var old = File.ReadAllText(OldPath);
        Assert.Equal(100, old.Length);
        Assert.EndsWith("TAIL", old);
        Assert.EndsWith("fresh", File.ReadAllText(LogPath).TrimEnd());
    }
}

public class TrayIconTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Tooltip_BothLimits_ShowsBothWithCountdowns()
    {
        var s = new UsageSnapshot
        {
            SessionUtilization = 0.45, SessionResetAt = Now.AddHours(2).AddMinutes(13),
            DailyUtilization = 0.63, DailyResetAt = Now.AddDays(3).AddHours(3),
        };

        var text = TrayIconManager.BuildTooltip(s, Now, stale: false, lastSuccess: Now);

        Assert.Equal("Claude Usage\nSession: 45% (resets in 2h 13m)\nWeekly: 63% (resets in 3d 3h)", text);
    }

    [Fact]
    public void Tooltip_NoSessionLimit_OmitsSessionAndSaysWhy()
    {
        var s = new UsageSnapshot { HasSessionLimit = false, DailyUtilization = 0.63, DailyResetAt = Now.AddDays(3) };

        var text = TrayIconManager.BuildTooltip(s, Now, stale: false, lastSuccess: Now);

        Assert.DoesNotContain("Session:", text);
        Assert.Contains("Weekly: 63%", text);
        Assert.Contains("No 5-hour limit", text);
    }

    [Fact]
    public void Tooltip_NoWeeklyLimit_OmitsWeekly()
    {
        var s = new UsageSnapshot { HasWeeklyLimit = false, SessionUtilization = 0.2 };

        var text = TrayIconManager.BuildTooltip(s, Now, stale: false, lastSuccess: Now);

        Assert.Contains("Session: 20%", text);
        Assert.DoesNotContain("Weekly:", text);
        Assert.Contains("No weekly limit", text);
    }

    [Fact]
    public void Tooltip_Stale_SaysOffline()
    {
        var text = TrayIconManager.BuildTooltip(new UsageSnapshot(), Now, stale: true, lastSuccess: Now.AddMinutes(-12));
        Assert.EndsWith("Offline, updated 12m ago", text);
    }

    [Fact]
    public void Tooltip_WorstCase_FitsNotifyIconLimit()
    {
        var s = new UsageSnapshot
        {
            SessionUtilization = 1, SessionResetAt = Now.AddHours(4).AddMinutes(59),
            DailyUtilization = 1, DailyResetAt = Now.AddDays(6).AddHours(23),
        };
        var text = TrayIconManager.BuildTooltip(s, Now, stale: true, lastSuccess: Now.AddDays(-3));
        Assert.True(text.Length <= 127, $"{text.Length} chars");
    }

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    public void RenderGauge_ProducesRequestedSizeWithALabelInTheMiddle(int size)
    {
        foreach (var pct in new[] { 0, 7, 63, 100 })
        {
            using var bmp = TrayIconRenderer.RenderGauge(size, pct);
            Assert.Equal(size, bmp.Width);
            Assert.Equal(size, bmp.Height);

            // Some near-white label pixels must exist in the central area (the digits).
            var c = size / 2;
            var r = size / 4;
            var bright = Enumerable.Range(c - r, 2 * r).SelectMany(x => Enumerable.Range(c - r, 2 * r)
                .Select(y => bmp.GetPixel(x, y))).Count(p => p.R > 200 && p.G > 200 && p.B > 200);
            Assert.True(bright > 2, $"size {size}, {pct}%: only {bright} label pixels");
        }
    }

    [Fact]
    public void RenderGauge_ArcColorFollowsUsageLevel()
    {
        using var low = TrayIconRenderer.RenderGauge(32, 100);
        // Top-center of the ring is the arc start; at 100% it's red.
        var p = low.GetPixel(16, 1);
        Assert.True(p.R > 180 && p.G < 120, $"expected red ring, got {p}");
    }
}
