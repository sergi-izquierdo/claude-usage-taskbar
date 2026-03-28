using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ClaudeUsageTaskbar.Helpers;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.ViewModels;

namespace ClaudeUsageTaskbar.Views;

public partial class AppBarWindow : Window
{
    private readonly AppBarViewModel _viewModel;
    private FlyoutWindow? _flyout;

    public FlyoutViewModel? FlyoutViewModel { get; set; }
    public TaskbarPosition DockPosition { get; set; } = TaskbarPosition.Right;

    public AppBarWindow(AppBarViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;

        Loaded += OnLoaded;
        Closing += OnClosing;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        ApplyDisplayMode(_viewModel.DisplayMode);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var width = AppBarViewModel.WidthForMode(_viewModel.DisplayMode);
        AppBarHelper.Register(this, width, DockPosition == TaskbarPosition.Left);
        UpdateBars();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        AppBarHelper.Unregister(this);
        Application.Current.Shutdown();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppBarViewModel.DisplayMode))
        {
            ApplyDisplayMode(_viewModel.DisplayMode);
            var width = AppBarViewModel.WidthForMode(_viewModel.DisplayMode);
            AppBarHelper.SetPosition(this, width, DockPosition == TaskbarPosition.Left);
        }

        if (e.PropertyName == nameof(AppBarViewModel.SessionPercent) ||
            e.PropertyName == nameof(AppBarViewModel.DailyPercent))
        {
            UpdateBars();
        }
    }

    private void ApplyDisplayMode(DisplayMode mode)
    {
        MinimalPanel.Visibility = mode == DisplayMode.Minimal ? Visibility.Visible : Visibility.Collapsed;
        CompactPanel.Visibility = mode == DisplayMode.CompactBars ? Visibility.Visible : Visibility.Collapsed;
        RichPanel.Visibility = mode == DisplayMode.Rich ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateBars()
    {
        // Set bar widths as percentage of track width.
        // CompactBars track is ~90px wide (220px window minus labels/padding).
        // Rich track is ~85px wide (320px window minus labels/padding/extra columns).
        var sessionWidth = Math.Max(0, Math.Min(90, _viewModel.SessionPercent * 0.9));
        var dailyWidth = Math.Max(0, Math.Min(90, _viewModel.DailyPercent * 0.9));

        if (SessionBar != null) SessionBar.Width = sessionWidth;
        if (DailyBar != null) DailyBar.Width = dailyWidth;
        if (SessionBarRich != null) SessionBarRich.Width = Math.Max(0, Math.Min(85, _viewModel.SessionPercent * 0.85));
        if (DailyBarRich != null) DailyBarRich.Width = Math.Max(0, Math.Min(85, _viewModel.DailyPercent * 0.85));
    }

    private void OnWidgetClick(object sender, MouseButtonEventArgs e)
    {
        if (_flyout != null && _flyout.IsVisible)
        {
            _flyout.Close();
            _flyout = null;
            return;
        }

        _flyout = new FlyoutWindow();
        if (FlyoutViewModel != null)
            _flyout.DataContext = FlyoutViewModel;
        _flyout.Left = Left;
        _flyout.Top = Top - 420 - 8;
        _flyout.Show();
    }
}
