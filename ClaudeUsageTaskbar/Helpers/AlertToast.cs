using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using WpfShapes = System.Windows.Shapes;

namespace ClaudeUsageTaskbar.Helpers;

/// <summary>
/// Compact toast popup near the system tray. Auto-dismisses after 4s, click to dismiss.
/// </summary>
public static class AlertToast
{
    private static Window? _current;

    public static void Show(string title, string message, bool isError = false)
    {
        if (!Application.Current.Dispatcher.CheckAccess())
        {
            Application.Current.Dispatcher.Invoke(() => Show(title, message, isError));
            return;
        }

        _current?.Close();

        var accentColor = isError
            ? Color.FromRgb(0xEF, 0x44, 0x44)
            : Color.FromRgb(0xEA, 0xB3, 0x08);
        var accentBrush = new SolidColorBrush(accentColor);
        accentBrush.Freeze();

        // Read theme-aware brushes from application resources
        var bgBrush = Application.Current.TryFindResource("ApplicationBackgroundBrush") as Brush
                      ?? new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x2E));
        var borderBrush = Application.Current.TryFindResource("ControlElevationBorderBrush") as Brush
                          ?? new SolidColorBrush(Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF));
        var primaryText = Application.Current.TryFindResource("TextFillColorPrimaryBrush") as Brush
                          ?? Brushes.White;
        var secondaryText = Application.Current.TryFindResource("TextFillColorSecondaryBrush") as Brush
                            ?? new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC));

        var win = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = true,
            ResizeMode = ResizeMode.NoResize,
            Width = 260,
            SizeToContent = SizeToContent.Height,
            ShowActivated = false,
        };

        // Outer card
        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = bgBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
        };

        // Inner layout: colored accent stripe on left + content
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Accent stripe
        var stripe = new WpfShapes.Rectangle { Fill = accentBrush, RadiusX = 1, RadiusY = 1 };
        stripe.Margin = new Thickness(4, 6, 0, 6);
        Grid.SetColumn(stripe, 0);
        grid.Children.Add(stripe);

        // Content
        var content = new StackPanel { Margin = new Thickness(10, 8, 12, 8) };
        content.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeights.SemiBold,
            Foreground = primaryText,
            FontSize = 12,
        });
        content.Children.Add(new TextBlock
        {
            Text = message,
            Foreground = secondaryText,
            FontSize = 11,
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);

        card.Child = grid;
        win.Content = card;

        win.MouseLeftButtonDown += (_, _) => win.Close();
        win.Closed += (_, _) => { if (_current == win) _current = null; };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        timer.Tick += (_, _) => { timer.Stop(); win.Close(); };

        win.Loaded += (_, _) =>
        {
            PositionNearTray(win);
            timer.Start();
        };

        _current = win;
        win.Show();
    }

    private static void PositionNearTray(Window win)
    {
        var screen = System.Windows.Forms.Screen.PrimaryScreen
                     ?? System.Windows.Forms.Screen.AllScreens.FirstOrDefault();
        if (screen == null) return;

        var workArea = screen.WorkingArea;
        var source = PresentationSource.FromVisual(win);
        var dpi = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;

        win.Left = (workArea.Right / dpi) - win.ActualWidth - 12;
        win.Top = (workArea.Bottom / dpi) - win.ActualHeight - 12;
    }
}
