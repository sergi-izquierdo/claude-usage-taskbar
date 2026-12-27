using System;

namespace ClaudeUsageTaskbar.Helpers;

public static class TimeFormat
{
    /// <summary>Compact duration: "3d 4h", "2h 13m", "12m", "&lt;1m".</summary>
    public static string Duration(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
        if (ts.TotalDays >= 1) return $"{(int)ts.TotalDays}d {ts.Hours}h";
        if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        if (ts.TotalMinutes >= 1) return $"{ts.Minutes}m";
        return "<1m";
    }

    /// <summary>Relative past time: "just now", "5m ago", "3h ago", "2d ago".</summary>
    public static string Ago(TimeSpan ts)
    {
        if (ts.TotalMinutes < 1) return "just now";
        if (ts.TotalHours < 1) return $"{(int)ts.TotalMinutes}m ago";
        if (ts.TotalDays < 1) return $"{(int)ts.TotalHours}h ago";
        return $"{(int)ts.TotalDays}d ago";
    }
}
