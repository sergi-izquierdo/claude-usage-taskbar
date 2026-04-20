using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ClaudeUsageTaskbar.Models;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ClaudeUsageTaskbar.Services;

/// <summary>
/// Makes claude.ai API calls through a hidden WebView2 instance,
/// bypassing Cloudflare TLS fingerprint checks that block HttpClient.
/// Shares the same user data folder as LoginWindow so cookies are inherited.
/// </summary>
public class BrowserApiService : IDisposable
{
    private WebView2? _webView;
    private Window? _hostWindow;
    private bool _ready;
    private int _messageId;

    public async Task InitializeAsync()
    {
        _hostWindow = new Window
        {
            Width = 1,
            Height = 1,
            Left = -32000,
            Top = -32000,
            ShowInTaskbar = false,
            ShowActivated = false,
            // Prevent WPF-UI implicit style from setting AllowsTransparency after Show()
            Style = new System.Windows.Style(),
        };
        _hostWindow.Show();

        _webView = new WebView2();
        _hostWindow.Content = _webView;

        var env = await CoreWebView2Environment.CreateAsync(
            userDataFolder: System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "claude-usage-taskbar", "webview2"));

        await _webView.EnsureCoreWebView2Async(env);

        // Navigate to claude.ai so the browser context is established
        var navTcs = new TaskCompletionSource<bool>();
        void NavHandler(object? s, CoreWebView2NavigationCompletedEventArgs e)
        {
            _webView.CoreWebView2.NavigationCompleted -= NavHandler;
            navTcs.TrySetResult(e.IsSuccess);
        }
        _webView.CoreWebView2.NavigationCompleted += NavHandler;
        _webView.CoreWebView2.Navigate("https://claude.ai");

        using var cts = new CancellationTokenSource(15000);
        cts.Token.Register(() => navTcs.TrySetResult(false));
        await navTcs.Task;

        _ready = true;
    }

    private async Task<string?> FetchJsonAsync(string url)
    {
        if (!_ready || _webView?.CoreWebView2 == null) return null;

        var id = Interlocked.Increment(ref _messageId);
        var tcs = new TaskCompletionSource<string?>();
        var prefix = $"{id}:";

        void MsgHandler(object? s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                var raw = e.TryGetWebMessageAsString();
                if (raw == null || !raw.StartsWith(prefix)) return;
                var body = raw.Substring(prefix.Length);
                tcs.TrySetResult(string.IsNullOrEmpty(body) ? null : body);
            }
            catch
            {
                tcs.TrySetResult(null);
            }
        }

        _webView.CoreWebView2.WebMessageReceived += MsgHandler;

        try
        {
            var js = $@"fetch('{url}', {{credentials: 'include'}})
                .then(r => r.ok ? r.text() : Promise.reject(r.status))
                .then(t => window.chrome.webview.postMessage('{id}:' + t))
                .catch(e => window.chrome.webview.postMessage('{id}:'))";

            await _webView.CoreWebView2.ExecuteScriptAsync(js);

            using var timeout = new CancellationTokenSource(10000);
            var completed = await Task.WhenAny(tcs.Task, Task.Delay(Timeout.Infinite, timeout.Token));
            if (completed != tcs.Task)
                return null;
            return await tcs.Task;
        }
        finally
        {
            // Always unsubscribe — prevents handler leaks regardless of
            // success, timeout, or exception in ExecuteScriptAsync.
            try { _webView.CoreWebView2.WebMessageReceived -= MsgHandler; } catch { }
        }
    }

    public async Task<List<ClaudeOrganization>?> FetchOrganizationsAsync()
    {
        var json = await OnUiThread(() => FetchJsonAsync("https://claude.ai/api/organizations"));
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<List<ClaudeOrganization>>(json);
        }
        catch
        {
            return null;
        }
    }

    public async Task<UsageFetchResult> FetchUsageAsync(string orgId)
    {
        var json = await OnUiThread(() =>
            FetchJsonAsync($"https://claude.ai/api/organizations/{orgId}/usage"));

        LogToFile($"FetchUsage raw: {json?[..Math.Min(300, json?.Length ?? 0)]}");

        if (string.IsNullOrEmpty(json))
            return new UsageFetchResult { Error = "Empty response" };

        try
        {
            var data = JsonSerializer.Deserialize<ClaudeUsageResponse>(json);
            if (data == null)
                return new UsageFetchResult { Error = "Parse error" };

            var snapshot = new UsageSnapshot
            {
                SessionUtilization = (data.FiveHour?.Utilization ?? 0) / 100.0,
                DailyUtilization = (data.SevenDay?.Utilization ?? 0) / 100.0,
                SessionResetAt = ParseTimestamp(data.FiveHour?.ResetsAt),
                DailyResetAt = ParseTimestamp(data.SevenDay?.ResetsAt),
                TierName = data.TierName,
                Timestamp = DateTimeOffset.UtcNow,
            };
            return new UsageFetchResult { IsSuccess = true, Snapshot = snapshot };
        }
        catch (Exception ex)
        {
            return new UsageFetchResult { Error = ex.Message };
        }
    }

    private static DateTimeOffset? ParseTimestamp(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        return DateTimeOffset.TryParse(value, out var result) ? result : null;
    }

    private async Task<T?> OnUiThread<T>(Func<Task<T?>> action)
    {
        if (Application.Current?.Dispatcher == null) return default;
        if (Application.Current.Dispatcher.CheckAccess())
            return await action();
        return await Application.Current.Dispatcher.InvokeAsync(action).Task.Unwrap();
    }

    private static void LogToFile(string msg)
    {
        try
        {
            var path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "claude-usage-taskbar", "debug.log");
            System.IO.File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss.fff}] [BrowserAPI] {msg}\n");
        }
        catch { }
    }

    public void Dispose()
    {
        _webView?.Dispose();
        _hostWindow?.Close();
    }
}
