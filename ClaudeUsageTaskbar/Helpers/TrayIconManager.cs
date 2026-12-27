using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using ClaudeUsageTaskbar.Models;
using DrawColor = System.Drawing.Color;
using Forms = System.Windows.Forms;

namespace ClaudeUsageTaskbar.Helpers;

/// <summary>
/// Manages the system tray NotifyIcon: a circular gauge with the usage
/// percentage in the middle, a tooltip with reset countdowns, and the context menu.
/// </summary>
public class TrayIconManager : IDisposable
{
    // Icon.FromHandle does not own the HICON. Without DestroyIcon, every
    // icon change leaks a GDI handle; Windows kills the process around
    // 10k handles (hours to days depending on poll interval).
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    private const int SM_CXSMICON = 49;

    // NotifyIcon.Text throws above 127 characters.
    private const int MaxTooltipLength = 127;

    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly int _iconSize;
    private Icon? _currentIcon;
    private IntPtr _currentHIcon;
    private string? _currentIconKey;

    public event Action? OnClick;
    public event Action? OnRefresh;
    public event Action? OnOpenUsagePage;
    public event Action? OnReLogin;
    public event Action? OnSettings;
    public event Action? OnQuit;

    public TrayIconManager()
    {
        _iconSize = GetTrayIconSize();
        _notifyIcon = new Forms.NotifyIcon
        {
            Visible = true,
            Text = "Claude Usage",
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Refresh now", null, (_, _) => OnRefresh?.Invoke());
        menu.Items.Add("Open usage page", null, (_, _) => OnOpenUsagePage?.Invoke());
        menu.Items.Add(new Forms.ToolStripSeparator());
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

        Update(new UsageSnapshot(), stale: false, lastSuccess: null);
    }

    /// <summary>
    /// Redraws the gauge (only when what it shows actually changed) and the tooltip.
    /// Safe to call on every UI tick to keep tooltip countdowns current.
    /// </summary>
    public void Update(UsageSnapshot snapshot, bool stale, DateTimeOffset? lastSuccess)
    {
        var percent = UsageSnapshot.ToPercent(snapshot.PrimaryUtilization);
        var key = snapshot.PrimaryLimit == null ? "none" : $"{percent}|{stale}";

        if (key != _currentIconKey)
        {
            using var bmp = snapshot.PrimaryLimit == null
                ? TrayIconRenderer.RenderSymbol(_iconSize, "-", TrayIconRenderer.Neutral)
                : TrayIconRenderer.RenderGauge(_iconSize, percent, stale);
            ReplaceIcon(bmp.GetHicon(), key);
        }

        _notifyIcon.Text = BuildTooltip(snapshot, DateTimeOffset.UtcNow, stale, lastSuccess);
    }

    public void SetLoginRequired()
    {
        using var bmp = TrayIconRenderer.RenderSymbol(_iconSize, "?", DrawColor.FromArgb(160, 160, 160));
        ReplaceIcon(bmp.GetHicon(), "login");
        _notifyIcon.Text = "Claude Usage\nLogin required (right-click > Re-login)";
    }

    public void ShowAlert(string title, string message, bool isError = false)
    {
        AlertToast.Show(title, message, isError);
    }

    public static string BuildTooltip(UsageSnapshot s, DateTimeOffset now, bool stale, DateTimeOffset? lastSuccess)
    {
        var lines = new List<string> { "Claude Usage" };

        if (s.HasSessionLimit)
            lines.Add($"Session: {UsageSnapshot.ToPercent(s.SessionUtilization)}%{ResetSuffix(s.SessionResetAt, now)}");
        if (s.HasWeeklyLimit)
            lines.Add($"Weekly: {UsageSnapshot.ToPercent(s.DailyUtilization)}%{ResetSuffix(s.DailyResetAt, now)}");

        var status = stale && lastSuccess != null
            ? $"Offline, updated {TimeFormat.Ago(now - lastSuccess.Value)}"
            : null;
        var reserved = status == null ? 0 : status.Length + 1;
        bool Fits(string line) => string.Join("\n", lines).Length + 1 + line.Length + reserved <= MaxTooltipLength;

        // The 127-char cap is tight. Header, session, weekly and the offline status
        // always stay; model limits are added while they fit, then the note.
        foreach (var scoped in s.ScopedLimits)
        {
            // Model allowances normally reset with the weekly limit; only repeat
            // the countdown when it differs, to save space.
            var sameReset = s.HasWeeklyLimit && scoped.ResetAt != null && s.DailyResetAt != null
                            && (scoped.ResetAt.Value - s.DailyResetAt.Value).Duration() < TimeSpan.FromHours(1);
            var line = $"{scoped.Name}: {UsageSnapshot.ToPercent(scoped.Utilization)}%{(sameReset ? "" : ResetSuffix(scoped.ResetAt, now))}";
            if (Fits(line)) lines.Add(line);
        }

        string? note = (s.HasSessionLimit, s.HasWeeklyLimit) switch
        {
            (false, false) => "No usage limits reported",
            (false, true) => "No 5-hour limit on this plan",
            (true, false) => "No weekly limit on this plan",
            _ => null,
        };
        if (note != null && Fits(note)) lines.Add(note);
        if (status != null) lines.Add(status);

        var text = string.Join("\n", lines);
        return text.Length <= MaxTooltipLength ? text : text[..MaxTooltipLength];
    }

    private static string ResetSuffix(DateTimeOffset? resetAt, DateTimeOffset now)
    {
        if (resetAt == null) return "";
        var remaining = resetAt.Value - now;
        return remaining <= TimeSpan.Zero
            ? " (resetting)"
            : $" (resets in {TimeFormat.Duration(remaining)})";
    }

    private void ReplaceIcon(IntPtr newHIcon, string key)
    {
        var oldIcon = _currentIcon;
        var oldHIcon = _currentHIcon;

        _currentHIcon = newHIcon;
        _currentIcon = Icon.FromHandle(newHIcon);
        _currentIconKey = key;
        _notifyIcon.Icon = _currentIcon;

        oldIcon?.Dispose();
        if (oldHIcon != IntPtr.Zero)
            DestroyIcon(oldHIcon);
    }

    /// <summary>
    /// Small-icon size for the system DPI (16 at 100%, 24 at 150%, 32 at 200%),
    /// so the gauge is rendered at native resolution instead of being upscaled.
    /// </summary>
    private static int GetTrayIconSize()
    {
        try
        {
            var size = GetSystemMetricsForDpi(SM_CXSMICON, GetDpiForSystem());
            return size >= 16 ? size : 16;
        }
        catch
        {
            return 16;
        }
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
