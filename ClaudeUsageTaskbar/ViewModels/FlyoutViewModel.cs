using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.ViewModels;

public partial class FlyoutViewModel : ObservableObject
{
    [ObservableProperty] private int _sessionPercent;
    [ObservableProperty] private int _dailyPercent;
    [ObservableProperty] private double _sessionUtilization;
    [ObservableProperty] private double _dailyUtilization;
    [ObservableProperty] private string _sessionResetText = "–";
    [ObservableProperty] private string _dailyResetText = "–";
    [ObservableProperty] private string _tierName = "–";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _orgName = "";

    public ObservableCollection<DailyUsagePoint> UsageHistory { get; } = new();

    public Action? RequestReLogin { get; set; }
    public Action? RequestSettings { get; set; }
    public Action? RequestQuit { get; set; }

    [RelayCommand]
    private void ReLogin() => RequestReLogin?.Invoke();

    [RelayCommand]
    private void OpenSettings() => RequestSettings?.Invoke();

    [RelayCommand]
    private void Quit() => RequestQuit?.Invoke();

    public void Update(UsageSnapshot snapshot)
    {
        SessionPercent = (int)(snapshot.SessionUtilization * 100);
        DailyPercent = (int)(snapshot.DailyUtilization * 100);
        SessionUtilization = snapshot.SessionUtilization;
        DailyUtilization = snapshot.DailyUtilization;
        TierName = snapshot.TierName ?? "–";

        if (snapshot.SessionResetAt != null)
        {
            var remaining = snapshot.SessionResetAt.Value - DateTimeOffset.UtcNow;
            SessionResetText = remaining > TimeSpan.Zero
                ? $"Resets in {FormatRemaining(remaining)}"
                : "Resetting...";
        }

        if (snapshot.DailyResetAt != null)
        {
            var remaining = snapshot.DailyResetAt.Value - DateTimeOffset.UtcNow;
            DailyResetText = remaining > TimeSpan.Zero
                ? $"Resets in {FormatRemaining(remaining)}"
                : "Resetting...";
        }
    }

    public void LoadHistory(System.Collections.Generic.List<UsageSnapshot> history)
    {
        UsageHistory.Clear();
        foreach (var snap in history)
        {
            UsageHistory.Add(new DailyUsagePoint
            {
                Date = snap.Timestamp.LocalDateTime.ToString("MM/dd"),
                SessionPercent = (int)(snap.SessionUtilization * 100),
                DailyPercent = (int)(snap.DailyUtilization * 100),
            });
        }
    }

    private static string FormatRemaining(TimeSpan ts) =>
        ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}h {ts.Minutes}m" : $"{ts.Minutes}m";
}

public class DailyUsagePoint
{
    public string Date { get; set; } = "";
    public int SessionPercent { get; set; }
    public int DailyPercent { get; set; }
}
