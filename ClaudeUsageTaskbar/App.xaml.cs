using System;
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
    private readonly ClaudeApiService _apiService = new();
    private readonly UsageCache _usageCache = new();

    private AppBarViewModel _appBarVm = null!;
    private FlyoutViewModel _flyoutVm = null!;
    private AppBarWindow _appBarWindow = null!;
    private CancellationTokenSource _pollCts = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Single-instance check
        _mutex = new Mutex(true, "ClaudeUsageTaskbar_SingleInstance", out bool isNew);
        if (!isNew)
        {
            MessageBox.Show("Claude Usage Taskbar is already running.", "Already Running",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var settings = _settingsService.Load();

        _appBarVm = new AppBarViewModel { DisplayMode = settings.DisplayMode };
        _flyoutVm = new FlyoutViewModel();

        // Wire flyout actions
        _flyoutVm.RequestReLogin = () => ShowLogin();
        _flyoutVm.RequestSettings = () => ShowSettings();
        _flyoutVm.RequestQuit = () => Shutdown();

        // Load cached data
        var cached = _usageCache.GetLatest();
        if (cached != null)
        {
            _appBarVm.UpdateUsage(cached);
            _flyoutVm.Update(cached);
        }

        _flyoutVm.LoadHistory(_usageCache.GetHistory());

        // Apply initial theme and listen for system changes
        ApplyTheme(settings.Theme);
        ThemeHelper.ListenForThemeChanges(isDark =>
        {
            if (_settingsService.Load().Theme == ThemeMode.FollowSystem)
                Wpf.Ui.Appearance.ApplicationThemeManager.Apply(
                    isDark ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light);
        });

        // Show AppBar
        _appBarWindow = new AppBarWindow(_appBarVm);
        _appBarWindow.FlyoutViewModel = _flyoutVm;
        _appBarWindow.DockPosition = settings.Position;
        _appBarWindow.Show();

        // Check session and start polling or show login
        if (_sessionManager.HasSession)
        {
            StartPolling();
        }
        else
        {
            ShowLogin();
        }
    }

    private void ShowLogin()
    {
        var login = new LoginWindow();
        if (login.ShowDialog() == true && login.CapturedSessionCookie != null)
        {
            _ = CompleteLogin(login.CapturedSessionCookie);
        }
    }

    private async Task CompleteLogin(string cookie)
    {
        var orgs = await _apiService.FetchOrganizationsAsync(cookie);
        if (orgs == null || orgs.Count == 0)
        {
            MessageBox.Show("Could not fetch organization info. Please try again.",
                "Login Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _sessionManager.Save(new StoredSession
        {
            OrganizationId = orgs[0].Id,
            OrganizationName = orgs[0].Name,
            SessionCookie = cookie,
        });

        _flyoutVm.OrgName = orgs[0].Name;
        _appBarVm.NeedsLogin = false;
        StartPolling();
    }

    private void StartPolling()
    {
        _pollCts.Cancel();
        _pollCts = new CancellationTokenSource();
        var token = _pollCts.Token;
        var settings = _settingsService.Load();

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                await PollOnce();
                try { await Task.Delay(settings.PollIntervalSeconds * 1000, token); }
                catch (TaskCanceledException) { break; }
            }
        }, token);
    }

    private async Task PollOnce()
    {
        var session = _sessionManager.Load();
        if (session == null) return;

        var result = await _apiService.FetchUsageAsync(session.OrganizationId, session.SessionCookie);

        Dispatcher.Invoke(() =>
        {
            if (result.IsSuccess && result.Snapshot != null)
            {
                _appBarVm.UpdateUsage(result.Snapshot);
                _flyoutVm.Update(result.Snapshot);
                _usageCache.Save(result.Snapshot);
                _flyoutVm.LoadHistory(_usageCache.GetHistory());
            }
            else if (result.SessionExpired)
            {
                _appBarVm.SetSessionExpired();
            }
            else
            {
                _appBarVm.SetNetworkError();
            }
        });
    }

    private void ShowSettings()
    {
        var vm = new SettingsViewModel(_settingsService);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.DisplayMode))
                _appBarVm.DisplayMode = vm.DisplayMode;
            if (e.PropertyName == nameof(SettingsViewModel.PollIntervalSeconds))
                StartPolling(); // Restart with new interval
            if (e.PropertyName == nameof(SettingsViewModel.Theme))
                ApplyTheme(vm.Theme);
            if (e.PropertyName == nameof(SettingsViewModel.Position))
            {
                _appBarWindow.DockPosition = vm.Position;
                AppBarHelper.SetPosition(_appBarWindow,
                    AppBarViewModel.WidthForMode(_appBarVm.DisplayMode),
                    vm.Position == TaskbarPosition.Left);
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
        Wpf.Ui.Appearance.ApplicationThemeManager.Apply(theme);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _pollCts.Cancel();
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
