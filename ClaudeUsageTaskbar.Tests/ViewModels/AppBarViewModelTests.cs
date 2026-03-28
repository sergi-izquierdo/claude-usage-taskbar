using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.ViewModels;

namespace ClaudeUsageTaskbar.Tests.ViewModels;

public class AppBarViewModelTests
{
    [Fact]
    public void UpdateUsage_SetsProperties()
    {
        var vm = new AppBarViewModel();
        vm.UpdateUsage(new UsageSnapshot
        {
            SessionUtilization = 0.72,
            DailyUtilization = 0.45,
            TierName = "Pro",
            SessionResetAt = DateTimeOffset.UtcNow.AddHours(2).AddMinutes(14),
        });

        Assert.Equal(72, vm.SessionPercent);
        Assert.Equal(45, vm.DailyPercent);
        Assert.Equal("Pro", vm.TierName);
        Assert.Contains("2h", vm.ResetCountdown);
    }

    [Fact]
    public void SessionExpired_ShowsLoginState()
    {
        var vm = new AppBarViewModel();
        vm.SetSessionExpired();

        Assert.True(vm.NeedsLogin);
        Assert.Equal("Login", vm.StatusText);
    }

    [Fact]
    public void WidthForMode_ReturnsCorrectValues()
    {
        Assert.Equal(120, AppBarViewModel.WidthForMode(DisplayMode.Minimal));
        Assert.Equal(220, AppBarViewModel.WidthForMode(DisplayMode.CompactBars));
        Assert.Equal(320, AppBarViewModel.WidthForMode(DisplayMode.Rich));
    }

    [Fact]
    public void Default_ShowsDashPlaceholders()
    {
        var vm = new AppBarViewModel();
        Assert.Equal("\u2013", vm.SessionText);
        Assert.Equal("\u2013", vm.DailyText);
    }
}
