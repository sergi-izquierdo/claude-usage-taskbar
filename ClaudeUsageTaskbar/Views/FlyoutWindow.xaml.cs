using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ClaudeUsageTaskbar.ViewModels;

namespace ClaudeUsageTaskbar.Views;

public partial class FlyoutWindow : Window
{
    static FlyoutWindow()
    {
        // Prevent WPF-UI theme manager from overriding the transparent background
        // which would break the rounded corners on the inner Border.
        BackgroundProperty.OverrideMetadata(typeof(FlyoutWindow),
            new FrameworkPropertyMetadata(
                System.Windows.Media.Brushes.Transparent,
                FrameworkPropertyMetadataOptions.None,
                null,
                (_, _) => System.Windows.Media.Brushes.Transparent));
    }

    private bool _alwaysOnTop;
    public bool AlwaysOnTop
    {
        get => _alwaysOnTop;
        set
        {
            _alwaysOnTop = value;
            Topmost = value;
        }
    }

    /// <summary>Called by App when the window needs repositioning (e.g. after expand/collapse).</summary>
    public Action? RequestReposition { get; set; }

    /// <summary>Called by App on first content-rendered paint, so position is accurate.</summary>
    public Action? RequestInitialPosition { get; set; }

    private FlyoutViewModel? _subscribedVm;

    public FlyoutWindow()
    {
        InitializeComponent();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Hide();
            else if (e.Key == Key.F5) _subscribedVm?.RefreshCommand.Execute(null);
        };

        DataContextChanged += OnDataContextChanged;
        Closed += (_, _) => Unsubscribe();
        ContentRendered += (_, _) => RequestInitialPosition?.Invoke();

        // Redraw on show: the theme may have changed while hidden, and updates
        // that arrived while hidden were skipped.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) UpdateChart();
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Unsubscribe();

        if (e.NewValue is FlyoutViewModel vm)
        {
            _subscribedVm = vm;
            vm.HistoryChanged += UpdateChart;
            vm.PropertyChanged += OnVmPropertyChanged;
            UpdateChart();
        }
    }

    private void Unsubscribe()
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.HistoryChanged -= UpdateChart;
            _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = null;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(FlyoutViewModel.IsExpanded):
                // After layout updates, reposition so the flyout grows upward
                Dispatcher.InvokeAsync(() => RequestReposition?.Invoke(),
                    System.Windows.Threading.DispatcherPriority.Loaded);
                UpdateChart();
                break;
            case nameof(FlyoutViewModel.HasSessionLimit):
            case nameof(FlyoutViewModel.HasWeeklyLimit):
            case nameof(FlyoutViewModel.LoginRequired):
            case nameof(FlyoutViewModel.HasLimitNote):
            case nameof(FlyoutViewModel.HasScopedLimits):
                // Rows appearing/disappearing change the height; keep the bottom anchored.
                Dispatcher.InvokeAsync(() => RequestReposition?.Invoke(),
                    System.Windows.Threading.DispatcherPriority.Loaded);
                UpdateChart();
                break;
            case nameof(FlyoutViewModel.SelectedChartRange):
                UpdateChart();
                break;
        }
    }

    private void UpdateChart()
    {
        // The chart is only visible when expanded; skip the work otherwise.
        if (_subscribedVm is not { IsExpanded: true } vm || !IsVisible) return;

        var now = DateTimeOffset.UtcNow;
        Chart.SetData(vm.GetFilteredHistory(now), vm.ChartStart(now), now,
            showSession: vm.HasSessionLimit, showWeekly: vm.HasWeeklyLimit);
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (!AlwaysOnTop)
            Hide();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Hide();
}
