using System.Windows;
using ClaudeUsageTaskbar.ViewModels;

namespace ClaudeUsageTaskbar.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
