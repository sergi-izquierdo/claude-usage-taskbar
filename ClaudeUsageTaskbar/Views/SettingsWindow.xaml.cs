using System.Windows;
using System.Windows.Input;
using ClaudeUsageTaskbar.ViewModels;

namespace ClaudeUsageTaskbar.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.RequestClose = () => Close();
    }

    private void OnDoneClick(object sender, RoutedEventArgs e) => Close();

    private void OnDragMove(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }
}
