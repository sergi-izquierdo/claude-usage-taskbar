using System;
using System.Collections.Generic;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.ViewModels;

namespace ClaudeUsageTaskbar.Tests.ViewModels;

public class FlyoutViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Update_NoSessionLimit_HidesSessionAndExplains()
    {
        var vm = new FlyoutViewModel();
        vm.Update(new UsageSnapshot
        {
            HasSessionLimit = false,
            DailyUtilization = 0.63,
            DailyResetAt = Now.AddDays(3),
            Timestamp = Now,
        }, Now);

        Assert.False(vm.HasSessionLimit);
        Assert.True(vm.HasWeeklyLimit);
        Assert.Equal(63, vm.WeeklyPercent);
        Assert.True(vm.HasLimitNote);
        Assert.Contains("5-hour", vm.LimitNote);
        Assert.False(vm.HasSessionPace);
        Assert.Equal("", vm.SessionProjection);
    }

    [Fact]
    public void Update_BothLimits_HasNoNote()
    {
        var vm = new FlyoutViewModel();
        vm.Update(new UsageSnapshot { Timestamp = Now }, Now);

        Assert.True(vm.HasSessionLimit);
        Assert.True(vm.HasWeeklyLimit);
        Assert.False(vm.HasLimitNote);
    }

    [Fact]
    public void Update_NoWeeklyLimit_HidesWeekly()
    {
        var vm = new FlyoutViewModel();
        vm.Update(new UsageSnapshot { HasWeeklyLimit = false, Timestamp = Now }, Now);

        Assert.False(vm.HasWeeklyLimit);
        Assert.Contains("weekly", vm.LimitNote);
    }

    [Fact]
    public void Tick_RecomputesCountdownsWithoutNewData()
    {
        var vm = new FlyoutViewModel();
        vm.Update(new UsageSnapshot { DailyResetAt = Now.AddHours(3), Timestamp = Now }, Now);
        Assert.Equal("3h 0m", vm.WeeklyResetText);

        vm.Tick(Now.AddMinutes(45));
        Assert.Equal("2h 15m", vm.WeeklyResetText);
    }

    [Fact]
    public void Tick_FlagsStaleDataAndSaysOffline()
    {
        var vm = new FlyoutViewModel { StaleAfter = TimeSpan.FromMinutes(5) };
        vm.Update(new UsageSnapshot { Timestamp = Now }, Now);
        Assert.False(vm.IsStale);
        Assert.Equal("Updated just now", vm.LastUpdatedText);

        vm.Tick(Now.AddMinutes(12));
        Assert.True(vm.IsStale);
        Assert.Equal("Offline, updated 12m ago", vm.LastUpdatedText);
    }

    [Fact]
    public void IsRefreshing_ShowsInStatusText()
    {
        var vm = new FlyoutViewModel();
        vm.Update(new UsageSnapshot { Timestamp = Now }, Now);

        vm.IsRefreshing = true;
        Assert.Equal("Refreshing...", vm.LastUpdatedText);
    }

    [Fact]
    public void Pace_WeeklyMarkerAndProjection()
    {
        // 63% used with 3.5 of 7 days elapsed: on course for ~126%, i.e. the
        // limit is hit before reset. Remaining 37% at 18%/day = ~2d 1h.
        var vm = new FlyoutViewModel();
        vm.Update(new UsageSnapshot
        {
            HasSessionLimit = false,
            DailyUtilization = 0.63,
            DailyResetAt = Now.AddDays(3.5),
            Timestamp = Now,
        }, Now);

        Assert.True(vm.HasWeeklyPace);
        Assert.Equal(0.5, vm.WeeklyPaceFraction, 6);
        Assert.StartsWith("Weekly: at this pace, limit in ~2d", vm.WeeklyProjection);
        Assert.Contains("50% of the week elapsed", vm.WeeklyPaceTooltip);
    }

    [Fact]
    public void ComputePace_UnderPace_ProjectsPercentAtReset()
    {
        var pace = FlyoutViewModel.ComputePace(0.30, Now.AddDays(3.5), UsageSnapshot.WeeklyWindow, Now);

        Assert.NotNull(pace);
        Assert.Equal("at this pace, ~60% by reset", pace!.Projection);
    }

    [Fact]
    public void ComputePace_TooEarly_HasMarkerButNoProjection()
    {
        var pace = FlyoutViewModel.ComputePace(0.02, Now.AddHours(4.9), UsageSnapshot.SessionWindow, Now);

        Assert.NotNull(pace);
        Assert.Equal("", pace!.Projection);
    }

    [Fact]
    public void ComputePace_NoActiveWindow_IsNull()
    {
        Assert.Null(FlyoutViewModel.ComputePace(0.5, null, UsageSnapshot.SessionWindow, Now));
        Assert.Null(FlyoutViewModel.ComputePace(0.5, Now.AddMinutes(-1), UsageSnapshot.SessionWindow, Now));
    }

    [Fact]
    public void ComputePace_AtLimit_SaysSo()
    {
        var pace = FlyoutViewModel.ComputePace(1.0, Now.AddHours(1), UsageSnapshot.SessionWindow, Now);
        Assert.Equal("limit reached", pace!.Projection);
    }

    [Fact]
    public void LoadHistory_RaisesOneChangeNotification()
    {
        var vm = new FlyoutViewModel();
        var raised = 0;
        vm.HistoryChanged += () => raised++;

        var history = new List<UsageSnapshot>();
        for (var i = 0; i < 500; i++) history.Add(new UsageSnapshot { Timestamp = Now.AddMinutes(i) });
        vm.LoadHistory(history);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void GetFilteredHistory_IncludesOnePointBeforeTheWindow()
    {
        var vm = new FlyoutViewModel { SelectedChartRange = ChartRange.Session };
        vm.LoadHistory(new List<UsageSnapshot>
        {
            new() { Timestamp = Now.AddHours(-10) },
            new() { Timestamp = Now.AddHours(-8) }, // start of a flat run that extends into the window
            new() { Timestamp = Now.AddHours(-1) },
        });

        var filtered = vm.GetFilteredHistory(Now);

        Assert.Equal(2, filtered.Count);
        Assert.Equal(Now.AddHours(-8), filtered[0].Timestamp);
    }
}
