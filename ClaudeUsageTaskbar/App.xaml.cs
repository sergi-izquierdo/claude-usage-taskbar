using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ClaudeUsageTaskbar.Helpers;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;
using ClaudeUsageTaskbar.ViewModels;
using ClaudeUsageTaskbar.Views;
using Microsoft.Win32;

namespace ClaudeUsageTaskbar;

public partial class App : Application
{
    private const string MutexName = @"Local\ClaudeUsageTaskbar_SingleInstance";
    private const string ShowFlyoutEventName = @"Local\ClaudeUsageTaskbar_ShowFlyout";
    private const string UsagePageUrl = "https://claude.ai/settings/usage";

    private static Mutex? _mutex;
    private EventWaitHandle? _showFlyoutEvent;
    private RegisteredWaitHandle? _showFlyoutWait;

    private readonly SettingsService _settingsService = new();
    private readonly SessionManager _sessionManager = new();
    private readonly UsageCache _usageCache = new();
    private BrowserApiService? _browserApi;

    private FlyoutViewModel _flyoutVm = null!;
    private TrayIconManager _tray = null!;
    private FlyoutWindow? _flyout;
    private DateTime _lastFlyoutHide = DateTime.MinValue;
    private CancellationTokenSource _pollCts = new();
    private readonly SemaphoreSlim _pollGate = new(1, 1);
    private DispatcherTimer? _uiTimer;
    private bool _loginRequired;
    private UsageSnapshot? _lastLoggedSnapshot;

    // Track last alert level to avoid repeated notifications (0=none, 1=orange, 2=red)
    private int _lastSessionAlertLevel;
    private int _lastWeeklyAlertLevel;
    private readonly System.Collections.Generic.Dictionary<string, int> _lastScopedAlertLevels = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Single-instance check. Local\ prefix scopes to current session so
        // multiple users on the same machine don't collide.
        _mutex = new Mutex(true, MutexName, out bool isNew);
        if (!isNew)
        {
            _mutex.Dispose();
            _mutex = null;

            // Launching again (Start menu, desktop shortcut) just opens the
            // running instance's flyout instead of showing an error dialog.
            if (EventWaitHandle.TryOpenExisting(ShowFlyoutEventName, out var showEvent))
            {
                showEvent.Set();
                showEvent.Dispose();
            }
            else
            {
                MessageBox.Show("Claude Usage Taskbar is already running.", "Already Running",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            Shutdown();
            return;
        }

        _showFlyoutEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowFlyoutEventName);
        _showFlyoutWait = ThreadPool.RegisterWaitForSingleObject(_showFlyoutEvent,
            (_, _) => Dispatcher.BeginInvoke(ShowFlyout), null, Timeout.Infinite, executeOnlyOnce: false);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var settings = _settingsService.Load();
        ApplyTheme(settings.Theme);
        ThemeHelper.ListenForThemeChanges(isDark =>
        {
            if (_settingsService.Load().Theme == ThemeMode.FollowSystem)
                ApplyTheme(ThemeMode.FollowSystem);
        });

        // Flyout view model
        _flyoutVm = new FlyoutViewModel { StaleAfter = StaleThreshold(settings.PollIntervalSeconds) };
        _flyoutVm.RequestReLogin = ReLogin;
        _flyoutVm.RequestSettings = () => ShowSettings();
        _flyoutVm.RequestQuit = () => Shutdown();
        _flyoutVm.RequestRefresh = RefreshNow;
        _flyoutVm.RequestOpenUsagePage = OpenUsagePage;

        // Load cached data
        var cached = _usageCache.GetLatest();
        if (cached != null)
            _flyoutVm.Update(cached);
        _flyoutVm.LoadHistory(_usageCache.GetHistory());

        // System tray icon
        _tray = new TrayIconManager();
        _tray.OnClick += ToggleFlyout;
        _tray.OnRefresh += RefreshNow;
        _tray.OnOpenUsagePage += OpenUsagePage;
        _tray.OnReLogin += ReLogin;
        _tray.OnSettings += () => Dispatcher.Invoke(ShowSettings);
        _tray.OnQuit += () => Dispatcher.Invoke(Shutdown);

        if (cached != null)
            _tray.Update(cached, _flyoutVm.IsStale, _flyoutVm.LastSuccessAt);

        // Keeps countdowns, "updated Xm ago" and the stale indicator current
        // between polls (with a 5 min poll interval they used to lag that long).
        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _uiTimer.Tick += (_, _) => RefreshTimeDependentUi();
        _uiTimer.Start();

        // After sleep/hibernate the data is hours old; refresh as soon as the
        // network is likely back instead of waiting for the next poll.
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        AppLog.Write($"Started v{typeof(App).Assembly.GetName().Version?.ToString(3)}. HasSession={_sessionManager.HasSession}");

        // If always-on-top, show flyout immediately
        if (settings.AlwaysOnTop)
            ShowFlyout();

        // Check session and start polling or show login
        if (_sessionManager.HasSession)
        {
            _ = InitBrowserApiAndStartPolling();
        }
        else
        {
            SetLoginRequired();
            AppLog.Write("No session, showing login");
            ShowLogin();
        }
    }

    private static TimeSpan StaleThreshold(int pollIntervalSeconds) =>
        TimeSpan.FromSeconds(Math.Max(300, pollIntervalSeconds * 3));

    private void RefreshTimeDependentUi()
    {
        _flyoutVm.Tick(DateTimeOffset.UtcNow);
        if (!_loginRequired && _flyoutVm.LastSnapshot != null)
            _tray.Update(_flyoutVm.LastSnapshot, _flyoutVm.IsStale, _flyoutVm.LastSuccessAt);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        AppLog.Write("Resumed from sleep; refreshing shortly");
        _ = Task.Delay(TimeSpan.FromSeconds(10)).ContinueWith(_ => RefreshNow(), TaskScheduler.Default);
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
            _flyoutVm.Tick(DateTimeOffset.UtcNow);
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
            AppLog.Write($"ShowFlyout CRASH: {ex}");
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

    private void ReLogin()
    {
        Dispatcher.Invoke(() =>
        {
            _sessionManager.Clear();
            ShowLogin();
        });
    }

    private void ShowLogin()
    {
        var login = new LoginWindow();
        var result = login.ShowDialog();
        AppLog.Write($"LoginWindow result={result}, captured={login.CapturedSessionCookie != null}");
        if (result == true && login.CapturedSessionCookie != null)
        {
            _ = CompleteLogin(login.CapturedSessionCookie);
        }
    }

    private async Task CompleteLogin(string cookie)
    {
        await InitBrowserApi();
        if (_browserApi == null)
        {
            MessageBox.Show("Could not initialize browser service.", "Error",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var orgs = await _browserApi.FetchOrganizationsAsync();
        AppLog.Write($"FetchOrganizations result: {orgs?.Count ?? -1} orgs");
        if (orgs == null || orgs.Count == 0)
        {
            MessageBox.Show("Could not fetch organization info. Please try again.",
                "Login Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var org = orgs.Count > 1 ? orgs.FirstOrDefault(o => !string.IsNullOrEmpty(o.Name)) ?? orgs[0] : orgs[0];
        AppLog.Write($"Session saved: org={org.Name}, id={org.Id}");

        _sessionManager.Save(new StoredSession
        {
            OrganizationId = org.Id,
            OrganizationName = org.Name,
            SessionCookie = cookie,
        });

        _flyoutVm.OrgName = org.Name;
        _loginRequired = false;
        _flyoutVm.LoginRequired = false;
        StartPolling();
    }

    private async Task InitBrowserApi()
    {
        if (_browserApi != null) return;
        try
        {
            AppLog.Write("Initializing BrowserApiService...");
            _browserApi = new BrowserApiService();
            await _browserApi.InitializeAsync();
            AppLog.Write("BrowserApiService ready");
        }
        catch (Exception ex)
        {
            AppLog.Write($"BrowserApiService init failed: {ex.Message}");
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
        var interval = TimeSpan.FromSeconds(_settingsService.Load().PollIntervalSeconds);
        _flyoutVm.StaleAfter = StaleThreshold((int)interval.TotalSeconds);

        AppLog.Write($"StartPolling: interval={interval.TotalSeconds}s");
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                await PollGuarded();
                try { await Task.Delay(interval, token); }
                catch (TaskCanceledException) { break; }
            }
        }, token);
    }

    /// <summary>Manual refresh (tray menu, flyout button, F5, resume from sleep).</summary>
    private void RefreshNow()
    {
        Dispatcher.BeginInvoke(() => _flyoutVm.IsRefreshing = true);
        _ = Task.Run(async () =>
        {
            await PollGuarded();
            await Dispatcher.BeginInvoke(() => _flyoutVm.IsRefreshing = false);
        });
    }

    /// <summary>Runs one poll unless one is already in flight (timer and manual refresh can overlap).</summary>
    private async Task PollGuarded()
    {
        if (!await _pollGate.WaitAsync(0)) return;
        try
        {
            await PollOnce();
        }
        catch (Exception ex)
        {
            AppLog.Write($"PollOnce exception: {ex.Message}");
        }
        finally
        {
            _pollGate.Release();
        }
    }

    private async Task PollOnce()
    {
        var session = _sessionManager.Load();
        if (session == null || _browserApi == null) return;

        var result = await _browserApi.FetchUsageAsync(session.OrganizationId);

        Dispatcher.Invoke(() =>
        {
            if (result.IsSuccess && result.Snapshot != null)
                OnUsageFetched(result.Snapshot);
            else if (result.SessionExpired)
                SetLoginRequired();
            else
                RefreshTimeDependentUi(); // may flip the UI to "offline"
        });
    }

    private void OnUsageFetched(UsageSnapshot snapshot)
    {
        // Log only when something changed (it used to log every poll).
        if (_lastLoggedSnapshot == null || !_lastLoggedSnapshot.HasSameValuesAs(snapshot))
        {
            AppLog.Write($"Usage: session={(snapshot.HasSessionLimit ? $"{UsageSnapshot.ToPercent(snapshot.SessionUtilization)}%" : "n/a")}, " +
                         $"weekly={(snapshot.HasWeeklyLimit ? $"{UsageSnapshot.ToPercent(snapshot.DailyUtilization)}%" : "n/a")}" +
                         string.Concat(snapshot.ScopedLimits.Select(l => $", {l.Name}={UsageSnapshot.ToPercent(l.Utilization)}%")));
            _lastLoggedSnapshot = snapshot;
        }

        _loginRequired = false;
        _flyoutVm.Update(snapshot);
        _usageCache.Save(snapshot);
        _flyoutVm.LoadHistory(_usageCache.GetHistory());
        _tray.Update(snapshot, _flyoutVm.IsStale, _flyoutVm.LastSuccessAt);

        var alertSettings = _settingsService.Load();
        if (!alertSettings.UsageAlerts) return;

        if (snapshot.HasSessionLimit)
            CheckAndAlert(UsageSnapshot.ToPercent(snapshot.SessionUtilization), alertSettings.WarnAtOrange,
                alertSettings.WarnAtRed, "Session", ref _lastSessionAlertLevel);
        if (snapshot.HasWeeklyLimit)
            CheckAndAlert(UsageSnapshot.ToPercent(snapshot.DailyUtilization), alertSettings.WarnAtOrange,
                alertSettings.WarnAtRed, "Weekly", ref _lastWeeklyAlertLevel);
        foreach (var scoped in snapshot.ScopedLimits)
        {
            var level = _lastScopedAlertLevels.GetValueOrDefault(scoped.Name);
            CheckAndAlert(UsageSnapshot.ToPercent(scoped.Utilization), alertSettings.WarnAtOrange,
                alertSettings.WarnAtRed, scoped.Name, ref level);
            _lastScopedAlertLevels[scoped.Name] = level;
        }
    }

    private void SetLoginRequired()
    {
        if (!_loginRequired)
            AppLog.Write("Session expired / login required");
        _loginRequired = true;
        _flyoutVm.LoginRequired = true;
        _tray.SetLoginRequired();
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

    private static void OpenUsagePage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(UsagePageUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Write($"OpenUsagePage failed: {ex.Message}");
        }
    }

    private void ShowSettings()
    {
        var vm = new SettingsViewModel(_settingsService);
        vm.RequestLogOut = ReLogin;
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

    protected override void OnExit(ExitEventArgs e)
    {
        _pollCts.Cancel();
        _uiTimer?.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _showFlyoutWait?.Unregister(null);
        _showFlyoutEvent?.Dispose();
        _tray?.Dispose();
        _browserApi?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
