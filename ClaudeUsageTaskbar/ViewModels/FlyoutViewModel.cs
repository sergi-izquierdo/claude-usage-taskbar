using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ClaudeUsageTaskbar.Helpers;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.ViewModels;

/// <summary>Where a limit window stands: how much of it has elapsed and where usage is heading.</summary>
public record PaceInfo(double ElapsedFraction, string Projection);

/// <summary>One model-scoped limit (e.g. Fable) shown as its own bar and table row.</summary>
public partial class ScopedLimitRow : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private int _percent;
    [ObservableProperty] private double _utilization;
    [ObservableProperty] private bool _hasPace;
    [ObservableProperty] private double _paceFraction;
    [ObservableProperty] private string _tooltip = "";
    [ObservableProperty] private string _projection = "";
    [ObservableProperty] private string _resetText = "--";
    [ObservableProperty] private string _elapsedText = "--";
    [ObservableProperty] private string _resetsAtText = "--";
}

public partial class FlyoutViewModel : ObservableObject
{
    [ObservableProperty] private int _sessionPercent;
    [ObservableProperty] private int _weeklyPercent;
    [ObservableProperty] private double _sessionUtilization;
    [ObservableProperty] private double _weeklyUtilization;

    // Limits the plan actually has (a null bucket in the API means "doesn't apply").
    [ObservableProperty] private bool _hasSessionLimit = true;
    [ObservableProperty] private bool _hasWeeklyLimit = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLimitNote))]
    private string _limitNote = "";

    [ObservableProperty] private string _sessionResetText = "--";
    [ObservableProperty] private string _weeklyResetText = "--";
    [ObservableProperty] private string _sessionElapsedText = "--";
    [ObservableProperty] private string _weeklyElapsedText = "--";
    [ObservableProperty] private string _sessionResetsAtText = "--";
    [ObservableProperty] private string _weeklyResetsAtText = "--";

    // Pace marker on each bar (fraction of the window elapsed) plus a projection.
    [ObservableProperty] private bool _hasSessionPace;
    [ObservableProperty] private double _sessionPaceFraction;
    [ObservableProperty] private string _sessionPaceTooltip = "";
    [ObservableProperty] private string _sessionProjection = "";
    [ObservableProperty] private bool _hasWeeklyPace;
    [ObservableProperty] private double _weeklyPaceFraction;
    [ObservableProperty] private string _weeklyPaceTooltip = "";
    [ObservableProperty] private string _weeklyProjection = "";

    [ObservableProperty] private string _lastUpdatedText = "";
    [ObservableProperty] private bool _isStale;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private bool _loginRequired;

    [ObservableProperty] private string _tierName = "--";
    [ObservableProperty] private string _orgName = "";
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private ChartRange _selectedChartRange = ChartRange.Week;

    public bool HasLimitNote => LimitNote.Length > 0;

    /// <summary>Model-scoped limits (e.g. Fable). Rows are updated in place so open tooltips survive refreshes.</summary>
    public ObservableCollection<ScopedLimitRow> ScopedLimits { get; } = new();

    [ObservableProperty] private bool _hasScopedLimits;

    /// <summary>Data older than this is flagged as stale (offline / failing polls).</summary>
    public TimeSpan StaleAfter { get; set; } = TimeSpan.FromMinutes(5);

    public UsageSnapshot? LastSnapshot { get; private set; }
    public DateTimeOffset? LastSuccessAt { get; private set; }

    private List<UsageSnapshot> _history = new();
    public IReadOnlyList<UsageSnapshot> History => _history;

    /// <summary>Raised once per history reload (not per item, which redrew the chart thousands of times).</summary>
    public event Action? HistoryChanged;

    public Action? RequestReLogin { get; set; }
    public Action? RequestSettings { get; set; }
    public Action? RequestQuit { get; set; }
    public Action? RequestRefresh { get; set; }
    public Action? RequestOpenUsagePage { get; set; }

    [RelayCommand]
    private void ReLogin() => RequestReLogin?.Invoke();

    [RelayCommand]
    private void OpenSettings() => RequestSettings?.Invoke();

    [RelayCommand]
    private void Quit() => RequestQuit?.Invoke();

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    [RelayCommand]
    private void Refresh() => RequestRefresh?.Invoke();

    [RelayCommand]
    private void OpenUsagePage() => RequestOpenUsagePage?.Invoke();

    public void Update(UsageSnapshot snapshot) => Update(snapshot, DateTimeOffset.UtcNow);

    public void Update(UsageSnapshot snapshot, DateTimeOffset now)
    {
        LastSnapshot = snapshot;
        LastSuccessAt = snapshot.Timestamp;
        LoginRequired = false;

        SessionPercent = UsageSnapshot.ToPercent(snapshot.SessionUtilization);
        WeeklyPercent = UsageSnapshot.ToPercent(snapshot.DailyUtilization);
        SessionUtilization = snapshot.SessionUtilization;
        WeeklyUtilization = snapshot.DailyUtilization;
        TierName = snapshot.TierName ?? "--";

        HasSessionLimit = snapshot.HasSessionLimit;
        HasWeeklyLimit = snapshot.HasWeeklyLimit;
        LimitNote = (snapshot.HasSessionLimit, snapshot.HasWeeklyLimit) switch
        {
            (false, false) => "No usage limits reported for this account",
            (false, true) => "No 5-hour session limit on your plan",
            (true, false) => "No weekly limit on your plan",
            _ => "",
        };

        Tick(now);
    }

    /// <summary>
    /// Recomputes everything time-dependent (countdowns, pace, "updated ago").
    /// Called on each poll and by a UI timer so the text never goes stale between polls.
    /// </summary>
    public void Tick(DateTimeOffset now)
    {
        var s = LastSnapshot;
        if (s != null)
        {
            (SessionResetText, SessionElapsedText, SessionResetsAtText) =
                WindowTexts(s.SessionResetAt, UsageSnapshot.SessionWindow, now, "HH:mm");
            (WeeklyResetText, WeeklyElapsedText, WeeklyResetsAtText) =
                WindowTexts(s.DailyResetAt, UsageSnapshot.WeeklyWindow, now, "ddd HH:mm");

            var sessionPace = s.HasSessionLimit
                ? ComputePace(s.SessionUtilization, s.SessionResetAt, UsageSnapshot.SessionWindow, now)
                : null;
            HasSessionPace = sessionPace != null;
            SessionPaceFraction = sessionPace?.ElapsedFraction ?? 0;
            SessionPaceTooltip = PaceTooltip(SessionPercent, sessionPace, "5-hour window");
            SessionProjection = sessionPace is { Projection.Length: > 0 } ? $"Session: {sessionPace.Projection}" : "";

            var weeklyPace = s.HasWeeklyLimit
                ? ComputePace(s.DailyUtilization, s.DailyResetAt, UsageSnapshot.WeeklyWindow, now)
                : null;
            HasWeeklyPace = weeklyPace != null;
            WeeklyPaceFraction = weeklyPace?.ElapsedFraction ?? 0;
            WeeklyPaceTooltip = PaceTooltip(WeeklyPercent, weeklyPace, "week");
            WeeklyProjection = weeklyPace is { Projection.Length: > 0 } ? $"Weekly: {weeklyPace.Projection}" : "";

            SyncScopedLimits(s.ScopedLimits, now);
        }

        IsStale = LastSuccessAt != null && now - LastSuccessAt.Value > StaleAfter;
        UpdateStatusText(now);
    }

    private void SyncScopedLimits(List<ScopedLimit> limits, DateTimeOffset now)
    {
        // Rebuild only when the set of limits changes; otherwise update rows in place.
        if (!ScopedLimits.Select(r => r.Name).SequenceEqual(limits.Select(l => l.Name)))
        {
            ScopedLimits.Clear();
            foreach (var limit in limits)
                ScopedLimits.Add(new ScopedLimitRow { Name = limit.Name, Label = limit.Name.ToUpperInvariant() });
        }

        for (var i = 0; i < limits.Count; i++)
        {
            var limit = limits[i];
            var row = ScopedLimits[i];
            var window = limit.IsWeekly ? UsageSnapshot.WeeklyWindow : UsageSnapshot.SessionWindow;
            var pace = limit.IsWeekly ? ComputePace(limit.Utilization, limit.ResetAt, window, now) : null;

            row.Percent = UsageSnapshot.ToPercent(limit.Utilization);
            row.Utilization = limit.Utilization;
            row.HasPace = pace != null;
            row.PaceFraction = pace?.ElapsedFraction ?? 0;
            row.Projection = pace is { Projection.Length: > 0 } ? $"{limit.Name}: {pace.Projection}" : "";
            (row.ResetText, row.ElapsedText, row.ResetsAtText) = WindowTexts(limit.ResetAt, window, now,
                limit.IsWeekly ? "ddd HH:mm" : "HH:mm");
            row.Tooltip = ScopedTooltip(limit, row.Percent, pace);
        }

        HasScopedLimits = ScopedLimits.Count > 0;
    }

    /// <summary>
    /// Explains how the model allowance relates to the overall weekly limit, which
    /// is otherwise confusing (e.g. "Fable 36%" while weekly is at 63%).
    /// </summary>
    private static string ScopedTooltip(ScopedLimit limit, int percent, PaceInfo? pace)
    {
        var lines = new List<string> { $"{percent}% of the {limit.Name} allowance used" };
        if (limit.ShareOfWeekly is { } used && limit.AllowanceOfWeekly is { } allowed)
            lines.Add($"{limit.Name} has used {UsageSnapshot.ToPercent(used)}% of your weekly limit (it can use up to {UsageSnapshot.ToPercent(allowed)}%)");
        else if (limit.ShareOfWeekly is { } usedOnly)
            lines.Add($"{limit.Name} has used {UsageSnapshot.ToPercent(usedOnly)}% of your weekly limit");
        if (pace != null)
        {
            lines.Add($"{UsageSnapshot.ToPercent(pace.ElapsedFraction)}% of the week elapsed (marker)");
            if (pace.Projection.Length > 0)
                lines.Add(char.ToUpper(pace.Projection[0]) + pace.Projection[1..]);
        }
        return string.Join("\n", lines);
    }

    partial void OnIsRefreshingChanged(bool value) => UpdateStatusText(DateTimeOffset.UtcNow);

    private void UpdateStatusText(DateTimeOffset now)
    {
        if (IsRefreshing)
            LastUpdatedText = "Refreshing...";
        else if (LastSuccessAt == null)
            LastUpdatedText = "";
        else
            LastUpdatedText = (IsStale ? "Offline, updated " : "Updated ") + TimeFormat.Ago(now - LastSuccessAt.Value);
    }

    /// <summary>
    /// Elapsed share of the window, and a linear projection of where usage ends up.
    /// Null when there's no active window (no reset time yet).
    /// </summary>
    public static PaceInfo? ComputePace(double utilization, DateTimeOffset? resetAt, TimeSpan window, DateTimeOffset now)
    {
        if (resetAt == null) return null;
        var remaining = resetAt.Value - now;
        if (remaining <= TimeSpan.Zero) return null;
        if (remaining > window) remaining = window;

        var elapsed = window - remaining;
        var fraction = elapsed / window;

        string projection;
        if (utilization >= 1)
            projection = "limit reached";
        else if (fraction < 0.05 || utilization <= 0)
            projection = ""; // too early to extrapolate meaningfully
        else
        {
            var secondsToLimit = (1 - utilization) * elapsed.TotalSeconds / utilization;
            projection = secondsToLimit < remaining.TotalSeconds
                ? $"at this pace, limit in ~{TimeFormat.Duration(TimeSpan.FromSeconds(secondsToLimit))}"
                : $"at this pace, ~{UsageSnapshot.ToPercent(utilization / fraction)}% by reset";
        }

        return new PaceInfo(fraction, projection);
    }

    private static string PaceTooltip(int percent, PaceInfo? pace, string windowName)
    {
        if (pace == null) return $"{percent}% used";
        var text = $"{percent}% used, {UsageSnapshot.ToPercent(pace.ElapsedFraction)}% of the {windowName} elapsed (marker)";
        return pace.Projection.Length > 0 ? $"{text}\n{char.ToUpper(pace.Projection[0])}{pace.Projection[1..]}" : text;
    }

    private static (string resetIn, string elapsed, string resetsAt) WindowTexts(
        DateTimeOffset? resetAt, TimeSpan window, DateTimeOffset now, string resetsAtFormat)
    {
        if (resetAt == null) return ("--", "--", "--");

        var remaining = resetAt.Value - now;
        if (remaining <= TimeSpan.Zero)
            return ("Resetting...", TimeFormat.Duration(window), "--");

        var elapsed = window - remaining;
        return (
            TimeFormat.Duration(remaining),
            elapsed > TimeSpan.Zero ? TimeFormat.Duration(elapsed) : "0m",
            resetAt.Value.LocalDateTime.ToString(resetsAtFormat));
    }

    public void LoadHistory(List<UsageSnapshot> history)
    {
        _history = history;
        HistoryChanged?.Invoke();
    }

    /// <summary>
    /// Points in the selected range, plus the last point before it: history is
    /// run-length compressed, so a flat run that began before the cutoff would
    /// otherwise leave the left edge of the chart empty.
    /// </summary>
    public List<UsageSnapshot> GetFilteredHistory(DateTimeOffset now)
    {
        var cutoff = ChartStart(now);
        var first = _history.FindIndex(s => s.Timestamp >= cutoff);
        if (first < 0) return _history.Count > 0 ? new List<UsageSnapshot> { _history[^1] } : new();
        return _history.GetRange(Math.Max(0, first - 1), _history.Count - Math.Max(0, first - 1));
    }

    /// <summary>Left edge of the chart's time axis for the selected range.</summary>
    public DateTimeOffset ChartStart(DateTimeOffset now) => SelectedChartRange switch
    {
        ChartRange.Session => now - UsageSnapshot.SessionWindow,
        ChartRange.Day => now.AddDays(-1),
        _ => _history.Count > 0 ? _history[0].Timestamp : now - UsageSnapshot.WeeklyWindow,
    };
}
