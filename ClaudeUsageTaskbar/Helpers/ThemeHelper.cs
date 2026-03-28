using System;
using Microsoft.Win32;

namespace ClaudeUsageTaskbar.Helpers;

public static class ThemeHelper
{
    private const string RegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string RegistryValueName = "AppsUseLightTheme";

    public static bool IsSystemDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath);
            var value = key?.GetValue(RegistryValueName);
            return value is int intVal && intVal == 0;
        }
        catch
        {
            return true;
        }
    }

    public static void ListenForThemeChanges(Action<bool> onThemeChanged)
    {
        SystemEvents.UserPreferenceChanged += (_, args) =>
        {
            if (args.Category == UserPreferenceCategory.General)
            {
                onThemeChanged(IsSystemDarkTheme());
            }
        };
    }
}
