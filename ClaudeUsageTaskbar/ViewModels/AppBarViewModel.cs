using System;
using CommunityToolkit.Mvvm.ComponentModel;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.ViewModels;

public partial class AppBarViewModel : ObservableObject
{
    [ObservableProperty] private int _sessionPercent;
    [ObservableProperty] private int _dailyPercent;
    [ObservableProperty] private double _sessionUtilization;
    [ObservableProperty] private double _dailyUtilization;
    [ObservableProperty] private string _sessionText = "\u2013";
    [ObservableProperty] private string _dailyText = "\u2013";
    [ObservableProperty] private string _resetCountdown = "";
    [ObservableProperty] private string _tierName = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _needsLogin;
    [ObservableProperty] private bool _hasData;
    [ObservableProperty] private bool _hasWarning;
    [ObservableProperty] private DisplayMode _displayMode = DisplayMode.CompactBars;

    private DateTimeOffset? _sessionResetAt;

    public void UpdateUsage(UsageSnapshot snapshot)
    {
        SessionUtilization = snapshot.SessionUtilization;
        DailyUtilization = snapshot.DailyUtilization;
        SessionPercent = (int)(snapshot.SessionUtilization * 100);
        DailyPercent = (int)(snapshot.DailyUtilization * 100);
        SessionText = $"{SessionPercent}%";
        DailyText = $"{DailyPercent}%";
        TierName = snapshot.TierName ?? "";
        _sessionResetAt = snapshot.SessionResetAt;
        NeedsLogin = false;
        HasData = true;
        HasWarning = false;
        StatusText = "";
        UpdateCountdown();
    }

    public void UpdateCountdown()
    {
        if (_sessionResetAt == null)
        {
            ResetCountdown = "";
            return;
        }

        var remaining = _sessionResetAt.Value - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            ResetCountdown = "0m";
            return;
        }

        ResetCountdown = remaining.TotalHours >= 1
            ? $"{(int)remaining.TotalHours}h {remaining.Minutes}m"
            : $"{remaining.Minutes}m";
    }

    public void SetSessionExpired()
    {
        NeedsLogin = true;
        StatusText = "Login";
    }

    public void SetNetworkError()
    {
        HasWarning = true;
    }

    public static double WidthForMode(DisplayMode mode) => mode switch
    {
        DisplayMode.Minimal => 120,
        DisplayMode.CompactBars => 220,
        DisplayMode.Rich => 320,
        _ => 220,
    };
}
