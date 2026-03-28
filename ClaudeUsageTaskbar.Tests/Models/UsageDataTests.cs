using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Tests.Models;

public class UsageDataTests
{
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
        Assert.Equal(DisplayMode.CompactBars, settings.DisplayMode);
        Assert.Equal(60, settings.PollIntervalSeconds);
        Assert.False(settings.StartOnLogin);
        Assert.Equal(TaskbarPosition.Right, settings.Position);
        Assert.Equal(ThemeMode.FollowSystem, settings.Theme);
    }
}
