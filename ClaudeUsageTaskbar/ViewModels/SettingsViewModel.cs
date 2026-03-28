using CommunityToolkit.Mvvm.ComponentModel;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;
using Microsoft.Win32;

namespace ClaudeUsageTaskbar.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;

    public SettingsViewModel(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _settings = settingsService.Load();
    }

    public DisplayMode DisplayMode
    {
        get => _settings.DisplayMode;
        set { _settings.DisplayMode = value; OnPropertyChanged(); Save(); }
    }

    public int PollIntervalSeconds
    {
        get => _settings.PollIntervalSeconds;
        set { _settings.PollIntervalSeconds = value; OnPropertyChanged(); Save(); }
    }

    public bool StartOnLogin
    {
        get => _settings.StartOnLogin;
        set { _settings.StartOnLogin = value; OnPropertyChanged(); Save(); UpdateStartOnLogin(value); }
    }

    public TaskbarPosition Position
    {
        get => _settings.Position;
        set { _settings.Position = value; OnPropertyChanged(); Save(); }
    }

    public ThemeMode Theme
    {
        get => _settings.Theme;
        set { _settings.Theme = value; OnPropertyChanged(); Save(); }
    }

    private void Save() => _settingsService.Save(_settings);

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
