using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using ClaudeUsageTaskbar.Models;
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
    public System.Action? RequestReposition { get; set; }

    /// <summary>Called by App on first content-rendered paint, so position is accurate.</summary>
    public System.Action? RequestInitialPosition { get; set; }

    private FlyoutViewModel? _subscribedVm;

    public FlyoutWindow()
    {
        InitializeComponent();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Hide();
        };

        DataContextChanged += OnDataContextChanged;
        Closed += OnWindowClosed;
        ContentRendered += (_, _) => RequestInitialPosition?.Invoke();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // Unsubscribe from old VM
        Unsubscribe();

        if (e.NewValue is FlyoutViewModel vm)
        {
            _subscribedVm = vm;
            vm.ChartHistory.CollectionChanged += OnChartHistoryChanged;
            vm.PropertyChanged += OnVmPropertyChanged;
            UpdateChart(vm);
        }
    }

    private void OnWindowClosed(object? sender, System.EventArgs e)
    {
        Unsubscribe();
    }

    private void Unsubscribe()
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.ChartHistory.CollectionChanged -= OnChartHistoryChanged;
            _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = null;
        }
    }

    private void OnChartHistoryChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (DataContext is FlyoutViewModel vm)
            UpdateChart(vm);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FlyoutViewModel.IsExpanded))
        {
            // After layout updates, reposition so the flyout grows upward
            Dispatcher.InvokeAsync(() => RequestReposition?.Invoke(),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
        if (e.PropertyName == nameof(FlyoutViewModel.SelectedChartRange))
        {
            if (DataContext is FlyoutViewModel vm)
                UpdateChart(vm);
        }
    }

    private void UpdateChart(FlyoutViewModel vm)
    {
        Chart.SetData(vm.GetFilteredHistory());
    }

    private void OnDeactivated(object? sender, System.EventArgs e)
    {
        if (!AlwaysOnTop)
            Hide();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Hide();
}
