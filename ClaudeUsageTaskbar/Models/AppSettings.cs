namespace ClaudeUsageTaskbar.Models;

public class AppSettings
{
    public int PollIntervalSeconds { get; set; } = 60;
    public bool StartOnLogin { get; set; }
    public ThemeMode Theme { get; set; } = ThemeMode.FollowSystem;
    public bool AlwaysOnTop { get; set; }
    public bool CompactMode { get; set; } = true;
    public int MonitorIndex { get; set; }
    public bool UsageAlerts { get; set; } = true;
    public int WarnAtOrange { get; set; } = 75;
    public int WarnAtRed { get; set; } = 90;
}
