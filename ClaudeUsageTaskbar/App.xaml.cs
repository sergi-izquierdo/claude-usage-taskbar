using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ClaudeUsageTaskbar.Helpers;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;
using ClaudeUsageTaskbar.ViewModels;
using ClaudeUsageTaskbar.Views;

namespace ClaudeUsageTaskbar;

public partial class App : Application
{
    private static Mutex? _mutex;

    private readonly SettingsService _settingsService = new();
    private readonly SessionManager _sessionManager = new();
    private readonly UsageCache _usageCache = new();
    private BrowserApiService? _browserApi;

    private FlyoutViewModel _flyoutVm = null!;
    private TrayIconManager _tray = null!;
    private FlyoutWindow? _flyout;
    private DateTime _lastFlyoutHide = DateTime.MinValue;
    private CancellationTokenSource _pollCts = new();

    // Track last alert level to avoid repeated notifications (0=none, 1=orange, 2=red)
    private int _lastSessionAlertLevel;
    private int _lastWeeklyAlertLevel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Single-instance check. Local\ prefix scopes to current session so
        // multiple users on the same machine don't collide.
        _mutex = new Mutex(true, @"Local\ClaudeUsageTaskbar_SingleInstance", out bool isNew);
        if (!isNew)
        {
            _mutex.Dispose();
            _mutex = null;
            MessageBox.Show("Claude Usage Taskbar is already running.", "Already Running",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var settings = _settingsService.Load();
        ApplyTheme(settings.Theme);
        ThemeHelper.ListenForThemeChanges(isDark =>
        {
            if (_settingsService.Load().Theme == ThemeMode.FollowSystem)
                ApplyTheme(ThemeMode.FollowSystem);
        });

        // Flyout view model
        _flyoutVm = new FlyoutViewModel();
        _flyoutVm.RequestReLogin = () => { _sessionManager.Clear(); ShowLogin(); };
        _flyoutVm.RequestSettings = () => ShowSettings();
        _flyoutVm.RequestQuit = () => Shutdown();

        // Load cached data
        var cached = _usageCache.GetLatest();
        if (cached != null)
            _flyoutVm.Update(cached);
        _flyoutVm.LoadHistory(_usageCache.GetHistory());

        // System tray icon
        _tray = new TrayIconManager();
        _tray.OnClick += ToggleFlyout;
        _tray.OnReLogin += () => { _sessionManager.Clear(); ShowLogin(); };
        _tray.OnSettings += () => Dispatcher.Invoke(ShowSettings);
        _tray.OnQuit += () => Dispatcher.Invoke(Shutdown);

        if (cached != null)
            _tray.UpdateIcon((int)(cached.SessionUtilization * 100), (int)(cached.DailyUtilization * 100));

        Log($"Tray icon shown. HasSession={_sessionManager.HasSession}");

        // If always-on-top, show flyout immediately
        if (settings.AlwaysOnTop)
            ShowFlyout();

        // Check session and start polling or show login
        if (_sessionManager.HasSession)
        {
            Log("Starting polling with saved session");
            _ = InitBrowserApiAndStartPolling();
        }
        else
        {
            _tray.SetLoginRequired();
            Log("No session, showing login");
            ShowLogin();
        }
    }

    private void ToggleFlyout()
    {
        Dispatcher.Invoke(() =>
        {
            if (_flyout != null && _flyout.IsVisible)
            {
                HideFlyout();
                return;
            }

            // If the click that arrived here is the same one that just caused
            // OnDeactivated to hide the window, don't immediately reopen it.
            if ((DateTime.UtcNow - _lastFlyoutHide).TotalMilliseconds < 300)
                return;

            ShowFlyout();
        });
    }

    private void HideFlyout()
    {
        if (_flyout == null) return;
        _flyout.Hide();
        _lastFlyoutHide = DateTime.UtcNow;
    }

    private void ShowFlyout()
    {
        try
        {
            var settings = _settingsService.Load();
            _flyoutVm.IsExpanded = !settings.CompactMode;
            var monitorIdx = settings.MonitorIndex;

            if (_flyout == null)
            {
                _flyout = new FlyoutWindow { DataContext = _flyoutVm };
                _flyout.AlwaysOnTop = settings.AlwaysOnTop;

                _flyout.RequestReposition = () =>
                {
                    if (_flyout != null && _flyout.IsVisible)
                        PositionFlyout(_flyout, _settingsService.Load().MonitorIndex);
                };
                _flyout.RequestInitialPosition = () =>
                {
                    if (_flyout != null)
                        PositionFlyout(_flyout, _settingsService.Load().MonitorIndex);
                };

                // Track hide events so tray clicks that caused a deactivation
                // don't immediately reopen the window.
                _flyout.IsVisibleChanged += (_, e) =>
                {
                    if (e.NewValue is false)
                        _lastFlyoutHide = DateTime.UtcNow;
                };

                _flyout.Closed += (_, _) => _flyout = null;
            }
            else
            {
                _flyout.AlwaysOnTop = settings.AlwaysOnTop;
            }

            _flyout.Show();
            _flyout.Activate();
            // ContentRendered handles first-time positioning once layout has
            // settled; reposition here too in case width/height are known.
            PositionFlyout(_flyout, monitorIdx);
        }
        catch (Exception ex)
        {
            Log($"ShowFlyout CRASH: {ex}");
            _flyout = null;
        }
    }

    private static void PositionFlyout(Window flyout, int monitorIndex)
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return;
        var screen = monitorIndex >= 0 && monitorIndex < screens.Length
            ? screens[monitorIndex]
            : screens[0];
        var workArea = screen.WorkingArea;

        // Use the TARGET monitor's DPI, not the window's current monitor DPI.
        // Screen.WorkingArea is in device pixels relative to that monitor.
        var dpi = GetDpiForPoint(workArea.Right - 1, workArea.Bottom - 1);

        var width = flyout.ActualWidth > 0 ? flyout.ActualWidth : flyout.Width;
        var height = flyout.ActualHeight > 0 ? flyout.ActualHeight : flyout.Height;

        flyout.Left = (workArea.Right / dpi) - width - 8;
        flyout.Top = (workArea.Bottom / dpi) - height - 8;
    }

    [System.Runtime.InteropServices.DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(WinPoint pt, uint dwFlags);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WinPoint { public int X; public int Y; }

    private static double GetDpiForPoint(int x, int y)
    {
        try
        {
            var hMon = MonitorFromPoint(new WinPoint { X = x, Y = y }, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (hMon == IntPtr.Zero) return 1.0;
            if (GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out var dx, out _) != 0) return 1.0;
            return dx / 96.0;
        }
        catch
        {
            return 1.0;
        }
    }

    private void ShowLogin()
    {
        var login = new LoginWindow();
        var result = login.ShowDialog();
        Log($"LoginWindow result={result}, cookie={login.CapturedSessionCookie?.Substring(0, Math.Min(10, login.CapturedSessionCookie?.Length ?? 0))}...");
        if (result == true && login.CapturedSessionCookie != null)
        {
            _ = CompleteLogin(login.CapturedSessionCookie);
        }
    }

    private async Task CompleteLogin(string cookie)
    {
        Log($"CompleteLogin called, cookie length={cookie.Length}");

        await InitBrowserApi();
        if (_browserApi == null)
        {
            MessageBox.Show("Could not initialize browser service.", "Error",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var orgs = await _browserApi.FetchOrganizationsAsync();
        Log($"FetchOrganizations result: {orgs?.Count ?? -1} orgs");
        if (orgs == null || orgs.Count == 0)
        {
            MessageBox.Show("Could not fetch organization info. Please try again.",
                "Login Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        for (int i = 0; i < orgs.Count; i++)
            Log($"  org[{i}]: id={orgs[i].Id}, name={orgs[i].Name}");

        var org = orgs.Count > 1 ? orgs.FirstOrDefault(o => !string.IsNullOrEmpty(o.Name)) ?? orgs[0] : orgs[0];
        Log($"Session saved: org={org.Name}, id={org.Id}");

        _sessionManager.Save(new StoredSession
        {
            OrganizationId = org.Id,
            OrganizationName = org.Name,
            SessionCookie = cookie,
        });

        _flyoutVm.OrgName = org.Name;
        StartPolling();
    }

    private async Task InitBrowserApi()
    {
        if (_browserApi != null) return;
        try
        {
            Log("Initializing BrowserApiService...");
            _browserApi = new BrowserApiService();
            await _browserApi.InitializeAsync();
            Log("BrowserApiService ready");
        }
        catch (Exception ex)
        {
            Log($"BrowserApiService init failed: {ex.Message}");
            _browserApi = null;
        }
    }

    private async Task InitBrowserApiAndStartPolling()
    {
        await InitBrowserApi();
        StartPolling();
    }

    private void StartPolling()
    {
        _pollCts.Cancel();
        _pollCts = new CancellationTokenSource();
        var token = _pollCts.Token;
        var settings = _settingsService.Load();

        Log($"StartPolling: interval={settings.PollIntervalSeconds}s");
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await PollOnce();
                }
                catch (Exception ex)
                {
                    Log($"PollOnce exception: {ex.Message}");
                }
                try { await Task.Delay(settings.PollIntervalSeconds * 1000, token); }
                catch (TaskCanceledException) { break; }
            }
        }, token);
    }

    private async Task PollOnce()
    {
        var session = _sessionManager.Load();
        if (session == null || _browserApi == null) return;

        var result = await _browserApi.FetchUsageAsync(session.OrganizationId);

        Dispatcher.Invoke(() =>
        {
            if (result.IsSuccess && result.Snapshot != null)
            {
                Log($"PollOnce: session={result.Snapshot.SessionUtilization:P0}, weekly={result.Snapshot.DailyUtilization:P0}");
                _flyoutVm.Update(result.Snapshot);
                _usageCache.Save(result.Snapshot);
                _flyoutVm.LoadHistory(_usageCache.GetHistory());
                _tray.UpdateIcon(
                    (int)(result.Snapshot.SessionUtilization * 100),
                    (int)(result.Snapshot.DailyUtilization * 100));

                // Check usage alert thresholds
                var alertSettings = _settingsService.Load();
                if (alertSettings.UsageAlerts)
                {
                    var sessionPct = (int)(result.Snapshot.SessionUtilization * 100);
                    var weeklyPct = (int)(result.Snapshot.DailyUtilization * 100);
                    CheckAndAlert(sessionPct, alertSettings.WarnAtOrange, alertSettings.WarnAtRed,
                        "Session", ref _lastSessionAlertLevel);
                    CheckAndAlert(weeklyPct, alertSettings.WarnAtOrange, alertSettings.WarnAtRed,
                        "Weekly", ref _lastWeeklyAlertLevel);
                }
            }
            else if (result.SessionExpired)
            {
                _tray.SetLoginRequired();
            }
        });
    }

    private void CheckAndAlert(int currentPercent, int orangeThreshold, int redThreshold,
        string label, ref int lastAlertLevel)
    {
        int newLevel = currentPercent >= redThreshold ? 2
                     : currentPercent >= orangeThreshold ? 1
                     : 0;

        // Only alert when crossing UP into a new level (not on every poll)
        if (newLevel > lastAlertLevel)
        {
            var isError = newLevel == 2;
            var severity = isError ? "Critical" : "Warning";
            _tray.ShowAlert($"Claude Usage {severity}",
                $"{label} usage at {currentPercent}% (threshold: {(isError ? redThreshold : orangeThreshold)}%)",
                isError);
        }

        lastAlertLevel = newLevel;
    }

    private void ShowSettings()
    {
        var vm = new SettingsViewModel(_settingsService);
        vm.RequestLogOut = () => { _sessionManager.Clear(); ShowLogin(); };
        vm.RequestTestAlert = () =>
        {
            _tray.ShowAlert("Claude Usage Warning (Test)",
                $"Session usage at {vm.WarnAtOrange}% (threshold: {vm.WarnAtOrange}%)");
        };

        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.PollIntervalSeconds))
                StartPolling();
            if (e.PropertyName == nameof(SettingsViewModel.Theme))
                ApplyTheme(vm.Theme);
            if (e.PropertyName == nameof(SettingsViewModel.AlwaysOnTop))
            {
                if (_flyout != null)
                    _flyout.AlwaysOnTop = vm.AlwaysOnTop;
                if (vm.AlwaysOnTop)
                    ShowFlyout();
            }
            if (e.PropertyName == nameof(SettingsViewModel.MonitorIndex))
            {
                if (_flyout != null && _flyout.IsVisible)
                    PositionFlyout(_flyout, vm.MonitorIndex);
            }
        };

        var win = new SettingsWindow(vm);
        win.ShowDialog();
    }

    private void ApplyTheme(ThemeMode mode)
    {
        var theme = mode switch
        {
            ThemeMode.Dark => Wpf.Ui.Appearance.ApplicationTheme.Dark,
            ThemeMode.Light => Wpf.Ui.Appearance.ApplicationTheme.Light,
            _ => ThemeHelper.IsSystemDarkTheme()
                ? Wpf.Ui.Appearance.ApplicationTheme.Dark
                : Wpf.Ui.Appearance.ApplicationTheme.Light,
        };
        // WindowBackdropType.None prevents WPF-UI from applying Mica/Acrylic
        // backdrop via DWM, which would break AllowsTransparency on frameless windows.
        Wpf.Ui.Appearance.ApplicationThemeManager.Apply(theme,
            Wpf.Ui.Controls.WindowBackdropType.None);

        // WPF-UI's RestoreContentBackground() sets the MainWindow's composition target
        // background to SystemColors.WindowColor (a solid color). This fills the entire
        // window rectangle BEHIND the WPF visual tree, making the rounded corner cutouts
        // of our inner Border visible as solid-colored squares. Reset it to transparent.
        foreach (Window win in Windows)
        {
            if (win.WindowStyle == WindowStyle.None && win.AllowsTransparency)
            {
                win.Background = System.Windows.Media.Brushes.Transparent;
                if (PresentationSource.FromVisual(win)
                    is System.Windows.Interop.HwndSource hwndSource
                    && hwndSource.CompositionTarget != null)
                {
                    hwndSource.CompositionTarget.BackgroundColor =
                        System.Windows.Media.Colors.Transparent;
                }
            }
        }
    }

    private static void Log(string msg)
    {
        try
        {
            var path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "claude-usage-taskbar", "debug.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _pollCts.Cancel();
        _tray?.Dispose();
        _browserApi?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
