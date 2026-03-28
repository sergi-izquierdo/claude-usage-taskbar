using System.Windows;
using System.Windows.Input;

namespace ClaudeUsageTaskbar.Views;

public partial class FlyoutWindow : Window
{
    public FlyoutWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private void OnDeactivated(object? sender, System.EventArgs e)
    {
        Close();
    }
}
