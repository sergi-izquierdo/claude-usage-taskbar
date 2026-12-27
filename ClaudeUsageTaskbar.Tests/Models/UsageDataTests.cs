using System;
using System.Text.Json;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Tests.Models;

public class UsageDataTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0.0, UsageLevel.Green)]
    [InlineData(0.59, UsageLevel.Green)]
    [InlineData(0.60, UsageLevel.Yellow)]
    [InlineData(0.84, UsageLevel.Yellow)]
    [InlineData(0.85, UsageLevel.Red)]
    [InlineData(1.0, UsageLevel.Red)]
    public void GetUsageLevel_ReturnsCorrectLevel(double utilization, UsageLevel expected)
    {
        var result = UsageSnapshot.GetUsageLevel(utilization);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void UsageSnapshot_DefaultValues_AreZero()
    {
        var snapshot = new UsageSnapshot();
        Assert.Equal(0.0, snapshot.SessionUtilization);
        Assert.Equal(0.0, snapshot.DailyUtilization);
        Assert.Null(snapshot.TierName);
    }

    [Fact]
    public void AppSettings_Defaults_AreCorrect()
    {
        var settings = new AppSettings();
        Assert.True(settings.CompactMode);
        Assert.Equal(60, settings.PollIntervalSeconds);
        Assert.False(settings.StartOnLogin);
        Assert.False(settings.AlwaysOnTop);
        Assert.Equal(ThemeMode.FollowSystem, settings.Theme);
    }

    [Theory]
    [InlineData(29.0, 29)] // 29 / 100.0 * 100 == 28.999..., truncation showed 28
    [InlineData(57.0, 57)]
    [InlineData(63.0, 63)]
    [InlineData(100.0, 100)]
    [InlineData(0.0, 0)]
    public void ToPercent_RoundsApiPercentagesBackExactly(double apiPercent, int expected)
    {
        Assert.Equal(expected, UsageSnapshot.ToPercent(apiPercent / 100.0));
    }

    [Fact]
    public void FromResponse_BothBuckets_SessionIsPrimary()
    {
        var snap = UsageSnapshot.FromResponse(Parse(
            """{"five_hour":{"utilization":40.0,"resets_at":"2026-11-15T14:00:00+00:00"},"seven_day":{"utilization":63.0,"resets_at":"2026-11-18T20:00:00+00:00"}}"""), Now);

        Assert.True(snap.HasSessionLimit);
        Assert.True(snap.HasWeeklyLimit);
        Assert.Equal(LimitKind.Session, snap.PrimaryLimit);
        Assert.Equal(0.40, snap.PrimaryUtilization, 6);
        Assert.Equal(Now, snap.Timestamp);
    }

    [Fact]
    public void FromResponse_NullFiveHour_MeansNoSessionLimit_WeeklyBecomesPrimary()
    {
        // Real shape observed since 2026-11-09 on a plan without the 5-hour limit.
        var snap = UsageSnapshot.FromResponse(Parse(
            """{"five_hour":null,"seven_day":{"utilization":63.0,"resets_at":"2026-11-18T20:00:00.284225+00:00","limit_dollars":null},"seven_day_opus":null}"""), Now);

        Assert.False(snap.HasSessionLimit);
        Assert.True(snap.HasWeeklyLimit);
        Assert.Equal(LimitKind.Weekly, snap.PrimaryLimit);
        Assert.Equal(0.63, snap.PrimaryUtilization, 6);
        Assert.NotNull(snap.DailyResetAt);
    }

    [Fact]
    public void FromResponse_NullSevenDay_MeansNoWeeklyLimit()
    {
        var snap = UsageSnapshot.FromResponse(Parse(
            """{"five_hour":{"utilization":12.0,"resets_at":null},"seven_day":null}"""), Now);

        Assert.True(snap.HasSessionLimit);
        Assert.False(snap.HasWeeklyLimit);
        Assert.Equal(LimitKind.Session, snap.PrimaryLimit);
    }

    [Fact]
    public void FromResponse_SessionBucketWithZeroAndNoReset_StillCountsAsALimit()
    {
        // {0%, resets_at:null} means "no window started yet", not "no limit".
        var snap = UsageSnapshot.FromResponse(Parse(
            """{"five_hour":{"utilization":0.0,"resets_at":null},"seven_day":{"utilization":5.0,"resets_at":null}}"""), Now);

        Assert.True(snap.HasSessionLimit);
        Assert.Null(snap.SessionResetAt);
    }

    [Fact]
    public void FromResponse_NoBuckets_HasNoPrimaryLimit()
    {
        var snap = UsageSnapshot.FromResponse(Parse("""{"five_hour":null,"seven_day":null}"""), Now);

        Assert.Null(snap.PrimaryLimit);
        Assert.Equal(0, snap.PrimaryUtilization);
    }

    [Fact]
    public void LegacyCachedSnapshot_WithoutLimitFlags_DefaultsToBothLimits()
    {
        var json = """{"SessionUtilization":0.2,"DailyUtilization":0.3,"SessionResetAt":null,"DailyResetAt":null,"TierName":null,"Timestamp":"2026-11-08T16:03:34+00:00"}""";
        var snap = JsonSerializer.Deserialize<UsageSnapshot>(json)!;

        Assert.True(snap.HasSessionLimit);
        Assert.True(snap.HasWeeklyLimit);
    }

    [Fact]
    public void Serialization_DoesNotPersistComputedProperties()
    {
        var json = JsonSerializer.Serialize(new UsageSnapshot());
        Assert.DoesNotContain("PrimaryLimit", json);
        Assert.DoesNotContain("PrimaryUtilization", json);
        Assert.Contains("HasSessionLimit", json);
    }

    private static ClaudeUsageResponse Parse(string json) =>
        JsonSerializer.Deserialize<ClaudeUsageResponse>(json)!;
}
