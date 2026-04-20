using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using ClaudeUsageTaskbar.Models;
using DrawColor = System.Drawing.Color;
using Forms = System.Windows.Forms;

namespace ClaudeUsageTaskbar.Helpers;

/// <summary>
/// Manages a system tray NotifyIcon with a dynamic usage-level indicator.
/// The icon is a small circular gauge that changes color based on session utilization.
/// </summary>
public class TrayIconManager : IDisposable
{
    // Icon.FromHandle does not own the HICON. Without DestroyIcon, every
    // UpdateIcon call leaks a GDI handle; Windows kills the process around
    // 10k handles (hours to days depending on poll interval).
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly Forms.NotifyIcon _notifyIcon;
    private Icon? _currentIcon;
    private IntPtr _currentHIcon;

    private void ReplaceIcon(IntPtr newHIcon)
    {
        var oldIcon = _currentIcon;
        var oldHIcon = _currentHIcon;

        _currentHIcon = newHIcon;
        _currentIcon = Icon.FromHandle(newHIcon);
        _notifyIcon.Icon = _currentIcon;

        oldIcon?.Dispose();
        if (oldHIcon != IntPtr.Zero)
            DestroyIcon(oldHIcon);
    }

    public event Action? OnClick;
    public event Action? OnReLogin;
    public event Action? OnSettings;
    public event Action? OnQuit;

    public TrayIconManager()
    {
        _notifyIcon = new Forms.NotifyIcon
        {
            Visible = true,
            Text = "Claude Usage",
        };

        // Context menu
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Re-login", null, (_, _) => OnReLogin?.Invoke());
        menu.Items.Add("Settings", null, (_, _) => OnSettings?.Invoke());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => OnQuit?.Invoke());
        _notifyIcon.ContextMenuStrip = menu;

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                OnClick?.Invoke();
        };

        // Initial icon
        UpdateIcon(new UsageSnapshot());
    }

    public void UpdateIcon(UsageSnapshot snapshot)
    {
        var sessionPercent = (int)(snapshot.SessionUtilization * 100);
        var dailyPercent = (int)(snapshot.DailyUtilization * 100);

        var level = UsageSnapshot.GetUsageLevel(snapshot.SessionUtilization);
        var color = level switch
        {
            UsageLevel.Green => DrawColor.FromArgb(76, 195, 138),   // #4CC38A
            UsageLevel.Yellow => DrawColor.FromArgb(234, 179, 8),   // #EAB308
            UsageLevel.Red => DrawColor.FromArgb(239, 68, 68),      // #EF4444
            _ => DrawColor.FromArgb(76, 195, 138),
        };

        ReplaceIcon(CreateGaugeHIcon(sessionPercent, color));

        var sessionSuffix = FormatResetSuffix(snapshot.SessionResetAt);
        var weeklySuffix = FormatResetSuffix(snapshot.DailyResetAt);
        _notifyIcon.Text =
            $"Claude Usage\nSession: {sessionPercent}%{sessionSuffix}\nWeekly: {dailyPercent}%{weeklySuffix}";
    }

    private static string FormatResetSuffix(DateTimeOffset? resetAt)
    {
        if (resetAt == null) return "";
        var remaining = resetAt.Value - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero) return " (resetting)";
        return $" ({FormatRemaining(remaining)})";
    }

    private static string FormatRemaining(TimeSpan ts)
    {
        if (ts.TotalDays >= 1) return $"{(int)ts.TotalDays}d {ts.Hours}h";
        if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        return $"{ts.Minutes}m";
    }

    public void ShowAlert(string title, string message, bool isError = false)
    {
        AlertToast.Show(title, message, isError);
    }

    public void SetLoginRequired()
    {
        ReplaceIcon(CreateTextHIcon("?", DrawColor.FromArgb(160, 160, 160)));
        _notifyIcon.Text = "Claude Usage - Login required";
    }

    private static IntPtr CreateGaugeHIcon(int percent, DrawColor color)
    {
        const int size = 16;
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Background circle
        using var bgBrush = new SolidBrush(DrawColor.FromArgb(50, 50, 50));
        g.FillEllipse(bgBrush, 1, 1, size - 2, size - 2);

        // Usage arc (sweep from top, clockwise)
        if (percent > 0)
        {
            float sweep = Math.Min(percent, 100) * 3.6f;
            using var pen = new Pen(color, 2.5f);
            g.DrawArc(pen, 2, 2, size - 4, size - 4, -90, sweep);
        }

        // Center dot
        using var dotBrush = new SolidBrush(color);
        g.FillEllipse(dotBrush, 5, 5, 6, 6);

        return bmp.GetHicon();
    }

    private static IntPtr CreateTextHIcon(string text, DrawColor color)
    {
        const int size = 16;
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var bgBrush = new SolidBrush(DrawColor.FromArgb(50, 50, 50));
        g.FillEllipse(bgBrush, 1, 1, size - 2, size - 2);

        using var font = new Font("Segoe UI", 8f, System.Drawing.FontStyle.Bold);
        using var textBrush = new SolidBrush(color);
        var measure = g.MeasureString(text, font);
        g.DrawString(text, font, textBrush,
            (size - measure.Width) / 2,
            (size - measure.Height) / 2);

        return bmp.GetHicon();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _currentIcon?.Dispose();
        if (_currentHIcon != IntPtr.Zero)
        {
            DestroyIcon(_currentHIcon);
            _currentHIcon = IntPtr.Zero;
        }
    }
}
