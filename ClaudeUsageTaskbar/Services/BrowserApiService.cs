using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ClaudeUsageTaskbar.Helpers;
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
    private string? _lastResponseShape;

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
            userDataFolder: System.IO.Path.Combine(AppLog.DataDirectory, "webview2"));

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

    /// <summary>
    /// Fetches <paramref name="url"/> inside the page. Status is the HTTP status
    /// code, or 0 when the request never got a response (offline, DNS, timeout).
    /// </summary>
    private async Task<(int Status, string? Body)> FetchAsync(string url)
    {
        if (!_ready || _webView?.CoreWebView2 == null) return (0, null);

        var id = Interlocked.Increment(ref _messageId);
        var tcs = new TaskCompletionSource<(int, string?)>();
        var prefix = $"{id}:";

        void MsgHandler(object? s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                // Message format: "{id}:{status}:{body}"
                var raw = e.TryGetWebMessageAsString();
                if (raw == null || !raw.StartsWith(prefix)) return;
                var rest = raw.Substring(prefix.Length);
                var sep = rest.IndexOf(':');
                var status = sep > 0 && int.TryParse(rest[..sep], out var code) ? code : 0;
                var body = sep >= 0 ? rest[(sep + 1)..] : "";
                tcs.TrySetResult((status, string.IsNullOrEmpty(body) ? null : body));
            }
            catch
            {
                tcs.TrySetResult((0, null));
            }
        }

        _webView.CoreWebView2.WebMessageReceived += MsgHandler;

        try
        {
            var js = $@"fetch('{url}', {{credentials: 'include'}})
                .then(r => r.text().then(t => window.chrome.webview.postMessage('{id}:' + r.status + ':' + t)))
                .catch(e => window.chrome.webview.postMessage('{id}:0:'))";

            await _webView.CoreWebView2.ExecuteScriptAsync(js);

            using var timeout = new CancellationTokenSource(10000);
            var completed = await Task.WhenAny(tcs.Task, Task.Delay(Timeout.Infinite, timeout.Token));
            if (completed != tcs.Task)
                return (0, null);
            return await tcs.Task;
        }
        finally
        {
            // Always unsubscribe: prevents handler leaks regardless of
            // success, timeout, or exception in ExecuteScriptAsync.
            try { _webView.CoreWebView2.WebMessageReceived -= MsgHandler; } catch { }
        }
    }

    public async Task<List<ClaudeOrganization>?> FetchOrganizationsAsync()
    {
        var (status, json) = await OnUiThread(() => FetchAsync("https://claude.ai/api/organizations"));
        if (status is < 200 or >= 300 || string.IsNullOrEmpty(json))
        {
            AppLog.Write("BrowserAPI", $"FetchOrganizations failed: status={status}");
            return null;
        }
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
        var (status, json) = await OnUiThread(() =>
            FetchAsync($"https://claude.ai/api/organizations/{orgId}/usage"));

        var result = InterpretUsageResponse(status, json, DateTimeOffset.UtcNow);

        if (result.IsSuccess)
        {
            // Log the full body only when its shape changes (e.g. a bucket becomes
            // null after a plan change) instead of every poll, which grew the log
            // to ~90 MB in older versions.
            var shape = ResponseShape(json!);
            if (shape != _lastResponseShape)
            {
                _lastResponseShape = shape;
                AppLog.Write("BrowserAPI", $"Usage response shape: {shape}\n  raw: {json![..Math.Min(4000, json.Length)]}");
            }
        }
        else
        {
            AppLog.Write("BrowserAPI",
                $"FetchUsage failed: status={status} expired={result.SessionExpired} error={result.Error} body={json?[..Math.Min(200, json.Length)]}");
        }

        return result;
    }

    /// <summary>Turns a raw status + body into a fetch result. Pure, for testing.</summary>
    public static UsageFetchResult InterpretUsageResponse(int status, string? body, DateTimeOffset now)
    {
        if (status == 0)
            return new UsageFetchResult { Error = "No response (offline?)" };

        // 401 is unambiguous. A 403 can also be a Cloudflare challenge page (HTML),
        // which is not an expired session, so only trust a 403 with a JSON body.
        if (status == 401 || (status == 403 && body?.TrimStart().StartsWith('{') == true))
            return new UsageFetchResult { SessionExpired = true };

        if (status is < 200 or >= 300)
            return new UsageFetchResult { Error = $"HTTP {status}" };

        if (string.IsNullOrEmpty(body))
            return new UsageFetchResult { Error = "Empty response" };

        try
        {
            var data = JsonSerializer.Deserialize<ClaudeUsageResponse>(body);
            if (data == null)
                return new UsageFetchResult { Error = "Parse error" };
            return new UsageFetchResult { IsSuccess = true, Snapshot = UsageSnapshot.FromResponse(data, now) };
        }
        catch (Exception ex)
        {
            return new UsageFetchResult { Error = ex.Message };
        }
    }

    /// <summary>Top-level keys of the response, each marked as null or present.</summary>
    public static string ResponseShape(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return doc.RootElement.ValueKind.ToString();
            return string.Join(",", doc.RootElement.EnumerateObject()
                .Select(p => p.Value.ValueKind == JsonValueKind.Null ? $"{p.Name}=null" : p.Name));
        }
        catch
        {
            return "unparseable";
        }
    }

    private static async Task<T> OnUiThread<T>(Func<Task<T>> action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
            return await action();
        return await dispatcher.InvokeAsync(action).Task.Unwrap();
    }

    public void Dispose()
    {
        _webView?.Dispose();
        _hostWindow?.Close();
    }
}
