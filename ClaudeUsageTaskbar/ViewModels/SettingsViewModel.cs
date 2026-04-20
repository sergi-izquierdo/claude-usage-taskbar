using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace ClaudeUsageTaskbar.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;

    public ObservableCollection<MonitorItem> Monitors { get; } = new();
    public ObservableCollection<PollIntervalItem> PollIntervals { get; } = new();

    public string AppVersion { get; }

    public System.Action? RequestLogOut { get; set; }
    public System.Action? RequestClose { get; set; }
    public System.Action? RequestTestAlert { get; set; }

    public SettingsViewModel(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _settings = settingsService.Load();

        AppVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1.0";

        RefreshMonitors();
        InitPollIntervals();
    }

    public bool StartOnLogin
    {
        get => _settings.StartOnLogin;
        set { _settings.StartOnLogin = value; OnPropertyChanged(); Save(); UpdateStartOnLogin(value); }
    }

    public bool AlwaysOnTop
    {
        get => _settings.AlwaysOnTop;
        set { _settings.AlwaysOnTop = value; OnPropertyChanged(); Save(); }
    }

    public bool CompactMode
    {
        get => _settings.CompactMode;
        set { _settings.CompactMode = value; OnPropertyChanged(); Save(); }
    }

    public bool UsageAlerts
    {
        get => _settings.UsageAlerts;
        set { _settings.UsageAlerts = value; OnPropertyChanged(); Save(); }
    }

    public int WarnAtOrange
    {
        get => _settings.WarnAtOrange;
        set { _settings.WarnAtOrange = value; OnPropertyChanged(); Save(); }
    }

    public int WarnAtRed
    {
        get => _settings.WarnAtRed;
        set { _settings.WarnAtRed = value; OnPropertyChanged(); Save(); }
    }

    public ThemeMode Theme
    {
        get => _settings.Theme;
        set { _settings.Theme = value; OnPropertyChanged(); Save(); }
    }

    public int MonitorIndex
    {
        get => _settings.MonitorIndex;
        set { _settings.MonitorIndex = value; OnPropertyChanged(); Save(); }
    }

    public int PollIntervalSeconds
    {
        get => _settings.PollIntervalSeconds;
        set { _settings.PollIntervalSeconds = value; OnPropertyChanged(); Save(); }
    }

    [RelayCommand]
    private void LogOut() => RequestLogOut?.Invoke();

    [RelayCommand]
    private void Done() => RequestClose?.Invoke();

    [RelayCommand]
    private void TestAlert() => RequestTestAlert?.Invoke();

    private void Save() => _settingsService.Save(_settings);

    private void RefreshMonitors()
    {
        Monitors.Clear();
        var screens = Forms.Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            var label = s.Primary
                ? $"Monitor {i + 1} (Primary) - {s.Bounds.Width}x{s.Bounds.Height}"
                : $"Monitor {i + 1} - {s.Bounds.Width}x{s.Bounds.Height}";
            Monitors.Add(new MonitorItem { Index = i, Label = label });
        }
    }

    private void InitPollIntervals()
    {
        PollIntervals.Add(new PollIntervalItem { Seconds = 30, Label = "Every 30s" });
        PollIntervals.Add(new PollIntervalItem { Seconds = 60, Label = "Every 1 min" });
        PollIntervals.Add(new PollIntervalItem { Seconds = 120, Label = "Every 2 min" });
        PollIntervals.Add(new PollIntervalItem { Seconds = 300, Label = "Every 5 min" });
    }

    private static void UpdateStartOnLogin(bool enabled)
    {
        const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string valueName = "ClaudeUsageTaskbar";

        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        if (key == null) return;

        if (enabled)
        {
            var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
            if (exePath != null)
                key.SetValue(valueName, $"\"{exePath}\"");
        }
        else
        {
            key.DeleteValue(valueName, throwOnMissingValue: false);
        }
    }
}

public class MonitorItem
{
    public int Index { get; set; }
    public string Label { get; set; } = "";
}

public class PollIntervalItem
{
    public int Seconds { get; set; }
    public string Label { get; set; } = "";
}
