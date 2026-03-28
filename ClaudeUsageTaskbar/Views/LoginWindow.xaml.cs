using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace ClaudeUsageTaskbar.Views;

public partial class LoginWindow : Window
{
    public string? CapturedSessionCookie { get; private set; }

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

            WebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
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
        var uri = WebView.CoreWebView2.Source;

        // After successful login, claude.ai redirects to the main page
        if (uri.StartsWith("https://claude.ai") && !uri.Contains("/login"))
        {
            await TryCaptureSessionCookie();
        }
    }

    private async Task TryCaptureSessionCookie()
    {
        try
        {
            var cookieManager = WebView.CoreWebView2.CookieManager;
            var cookies = await cookieManager.GetCookiesAsync("https://claude.ai");
            var sessionCookie = cookies.FirstOrDefault(c => c.Name == "sessionKey");

            if (sessionCookie != null)
            {
                CapturedSessionCookie = sessionCookie.Value;
                DialogResult = true;
                Close();
            }
        }
        catch
        {
            // Ignore — user may still be navigating
        }
    }
}
