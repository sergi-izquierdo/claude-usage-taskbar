using System;
using Microsoft.Win32;

namespace ClaudeUsageTaskbar.Helpers;

/// <summary>
/// "Launch at startup" via the HKCU Run key. Uses the same value name as the
/// installer so the setting and the installer agree, and uninstall cleans it up.
/// </summary>
public static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Claude Usage Taskbar";

    // Written by the Settings toggle in v1.0/v1.1. Having both values made Windows
    // launch two instances at login (the second one showed "already running").
    private const string LegacyValueName = "ClaudeUsageTaskbar";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) != null || key?.GetValue(LegacyValueName) != null;
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key == null) return;

            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);

            if (enabled && Environment.ProcessPath is { } exePath)
                key.SetValue(ValueName, $"\"{exePath}\"");
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            AppLog.Write($"StartupRegistration.SetEnabled({enabled}) failed: {ex.Message}");
        }
    }
}
