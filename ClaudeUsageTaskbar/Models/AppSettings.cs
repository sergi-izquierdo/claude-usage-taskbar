namespace ClaudeUsageTaskbar.Models;

public class AppSettings
{
    public DisplayMode DisplayMode { get; set; } = DisplayMode.CompactBars;
    public int PollIntervalSeconds { get; set; } = 60;
    public bool StartOnLogin { get; set; }
    public TaskbarPosition Position { get; set; } = TaskbarPosition.Right;
    public ThemeMode Theme { get; set; } = ThemeMode.FollowSystem;
}
