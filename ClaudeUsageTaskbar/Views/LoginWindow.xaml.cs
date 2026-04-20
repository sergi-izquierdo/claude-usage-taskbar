using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace ClaudeUsageTaskbar.Views;

public partial class LoginWindow : Window
{
    public string? CapturedSessionCookie { get; private set; }
    public string? CapturedAllCookies { get; private set; }

    public LoginWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(
                userDataFolder: System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "claude-usage-taskbar", "webview2"));

            await WebView.EnsureCoreWebView2Async(env);
            LoadingText.Visibility = Visibility.Collapsed;

            // Navigate to login page — listen for successful login
            WebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            WebView.CoreWebView2.SourceChanged += OnSourceChanged;
            WebView.CoreWebView2.Navigate("https://claude.ai/login");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"WebView2 Runtime is required but not found.\n\n" +
                $"Please install it from:\nhttps://developer.microsoft.com/en-us/microsoft-edge/webview2/\n\n" +
                $"Error: {ex.Message}",
                "WebView2 Required",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            Close();
        }
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        // async void at the event boundary: an unhandled exception would crash
        // the process. All logic must be wrapped in try/catch.
        try
        {
            var uri = WebView.CoreWebView2.Source;
            System.Diagnostics.Debug.WriteLine($"[LoginWindow] NavigationCompleted: {uri}");

            if (!uri.StartsWith("https://claude.ai") || uri.Contains("/login") || uri.Contains("/oauth"))
                return;

            System.Diagnostics.Debug.WriteLine("[LoginWindow] URL matched post-login, attempting cookie capture...");

            await Task.Delay(1000);
            if (await TryCaptureSessionCookie()) return;

            await Task.Delay(3000);
            if (await TryCaptureSessionCookie(showDebugOnFail: true)) return;

            for (int i = 0; i < 5; i++)
            {
                await Task.Delay(2000);
                System.Diagnostics.Debug.WriteLine($"[LoginWindow] Polling attempt {i + 1}/5...");
                if (await TryCaptureSessionCookie(showDebugOnFail: i == 4)) return;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[LoginWindow] NavigationCompleted crashed: {ex}");
        }
    }

    private async void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        try
        {
            var uri = WebView.CoreWebView2.Source;
            System.Diagnostics.Debug.WriteLine($"[LoginWindow] SourceChanged: {uri}");

            if (!uri.StartsWith("https://claude.ai") || uri.Contains("/login") || uri.Contains("/oauth"))
                return;

            await Task.Delay(1500);
            await TryCaptureSessionCookie();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[LoginWindow] SourceChanged crashed: {ex}");
        }
    }

    private async Task<bool> TryCaptureSessionCookie(bool showDebugOnFail = false)
    {
        try
        {
            var cookieManager = WebView.CoreWebView2.CookieManager;
            var cookies = await cookieManager.GetCookiesAsync("https://claude.ai");

            var sessionCookie = cookies.FirstOrDefault(c => c.Name == "sessionKey");

            if (sessionCookie != null)
            {
                CapturedSessionCookie = sessionCookie.Value;
                CapturedAllCookies = string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"));
                DialogResult = true;
                Close();
                return true;
            }

            if (showDebugOnFail)
            {
                var names = string.Join("\n", cookies.Select(c => $"  {c.Name} = {c.Value.Substring(0, Math.Min(20, c.Value.Length))}..."));
                MessageBox.Show($"No 'sessionKey' cookie found.\n\nAvailable cookies:\n{names}",
                    "Cookie Debug", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            return false;
        }
        catch
        {
            return false;
        }
    }
}
