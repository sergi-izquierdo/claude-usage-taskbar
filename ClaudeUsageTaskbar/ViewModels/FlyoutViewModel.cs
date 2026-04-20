using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.ViewModels;

public partial class FlyoutViewModel : ObservableObject
{
    [ObservableProperty] private int _sessionPercent;
    [ObservableProperty] private int _weeklyPercent;
    [ObservableProperty] private double _sessionUtilization;
    [ObservableProperty] private double _weeklyUtilization;
    [ObservableProperty] private string _sessionResetText = "--";
    [ObservableProperty] private string _weeklyResetText = "--";
    [ObservableProperty] private string _sessionElapsedText = "--";
    [ObservableProperty] private string _weeklyElapsedText = "--";
    [ObservableProperty] private string _sessionResetsAtText = "--";
    [ObservableProperty] private string _weeklyResetsAtText = "--";
    [ObservableProperty] private string _tierName = "--";
    [ObservableProperty] private string _orgName = "";
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private ChartRange _selectedChartRange = ChartRange.Week;

    public ObservableCollection<UsageSnapshot> ChartHistory { get; } = new();

    public Action? RequestReLogin { get; set; }
    public Action? RequestSettings { get; set; }
    public Action? RequestQuit { get; set; }

    [RelayCommand]
    private void ReLogin() => RequestReLogin?.Invoke();

    [RelayCommand]
    private void OpenSettings() => RequestSettings?.Invoke();

    [RelayCommand]
    private void Quit() => RequestQuit?.Invoke();

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    public void Update(UsageSnapshot snapshot)
    {
        SessionPercent = (int)(snapshot.SessionUtilization * 100);
        WeeklyPercent = (int)(snapshot.DailyUtilization * 100);
        SessionUtilization = snapshot.SessionUtilization;
        WeeklyUtilization = snapshot.DailyUtilization;
        TierName = snapshot.TierName ?? "--";

        if (snapshot.SessionResetAt != null)
        {
            var remaining = snapshot.SessionResetAt.Value - DateTimeOffset.UtcNow;
            if (remaining > TimeSpan.Zero)
            {
                SessionResetText = FormatRemaining(remaining);
                // Session window is 5 hours
                var elapsed = TimeSpan.FromHours(5) - remaining;
                SessionElapsedText = elapsed > TimeSpan.Zero ? FormatRemaining(elapsed) : "0m";
                SessionResetsAtText = snapshot.SessionResetAt.Value.LocalDateTime.ToString("HH:mm");
            }
            else
            {
                SessionResetText = "Resetting...";
                SessionElapsedText = "5h";
                SessionResetsAtText = "--";
            }
        }

        if (snapshot.DailyResetAt != null)
        {
            var remaining = snapshot.DailyResetAt.Value - DateTimeOffset.UtcNow;
            if (remaining > TimeSpan.Zero)
            {
                WeeklyResetText = FormatRemaining(remaining);
                // Weekly window is 7 days
                var elapsed = TimeSpan.FromDays(7) - remaining;
                WeeklyElapsedText = elapsed > TimeSpan.Zero ? FormatRemaining(elapsed) : "0m";
                WeeklyResetsAtText = snapshot.DailyResetAt.Value.LocalDateTime.ToString("MMM d");
            }
            else
            {
                WeeklyResetText = "Resetting...";
                WeeklyElapsedText = "7d";
                WeeklyResetsAtText = "--";
            }
        }
    }

    public void LoadHistory(List<UsageSnapshot> history)
    {
        ChartHistory.Clear();
        foreach (var snap in history)
            ChartHistory.Add(snap);
    }

    public List<UsageSnapshot> GetFilteredHistory()
    {
        var cutoff = SelectedChartRange switch
        {
            ChartRange.Session => DateTimeOffset.UtcNow.AddHours(-5),
            ChartRange.Day => DateTimeOffset.UtcNow.AddDays(-1),
            _ => DateTimeOffset.MinValue,
        };
        return ChartHistory.Where(s => s.Timestamp >= cutoff).ToList();
    }

    private static string FormatRemaining(TimeSpan ts)
    {
        if (ts.TotalDays >= 1)
            return $"{(int)ts.TotalDays}d {ts.Hours}h";
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        return $"{ts.Minutes}m";
    }
}
