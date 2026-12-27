using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ClaudeUsageTaskbar.Models;
using Brush = System.Windows.Media.Brush;

namespace ClaudeUsageTaskbar.Views;

public partial class UsageChart : System.Windows.Controls.UserControl
{
    private static readonly SolidColorBrush SessionBrush = new(Color.FromRgb(0x8B, 0x5C, 0xF6));
    private static readonly SolidColorBrush WeeklyBrush = new(Color.FromRgb(0xA7, 0x8B, 0xFA));
    private static readonly SolidColorBrush FallbackGridBrush = new(Color.FromArgb(0x30, 0x80, 0x80, 0x80));
    private static readonly SolidColorBrush FallbackLabelBrush = new(Color.FromArgb(0xA0, 0x80, 0x80, 0x80));

    static UsageChart()
    {
        SessionBrush.Freeze();
        WeeklyBrush.Freeze();
        FallbackGridBrush.Freeze();
        FallbackLabelBrush.Freeze();
    }

    private List<UsageSnapshot>? _data;
    private DateTimeOffset _start;
    private DateTimeOffset _end;
    private bool _showSession = true;
    private bool _showWeekly = true;

    public UsageChart()
    {
        InitializeComponent();
    }

    /// <summary>Plots <paramref name="snapshots"/> on a fixed time axis from <paramref name="start"/> to <paramref name="end"/>.</summary>
    public void SetData(List<UsageSnapshot> snapshots, DateTimeOffset start, DateTimeOffset end,
        bool showSession, bool showWeekly)
    {
        _data = snapshots;
        _start = start;
        _end = end;
        _showSession = showSession;
        _showWeekly = showWeekly;
        DrawChart();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => DrawChart();
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => DrawChart();

    private void DrawChart()
    {
        ChartCanvas.Children.Clear();

        var width = ChartCanvas.ActualWidth;
        var height = ChartCanvas.ActualHeight;
        if (width <= 0 || height <= 0 || _data == null) return;

        // Resolved at draw time so the chart follows light/dark theme changes.
        var gridBrush = TryFindResource("ControlStrokeColorDefaultBrush") as Brush ?? FallbackGridBrush;
        var labelBrush = TryFindResource("TextFillColorTertiaryBrush") as Brush ?? FallbackLabelBrush;

        const double leftMargin = 32;
        const double bottomMargin = 20;
        const double topMargin = 4;
        var chartWidth = width - leftMargin;
        var chartHeight = height - bottomMargin - topMargin;

        // Grid lines at 0%, 25%, 50%, 75%, 100%
        for (int i = 0; i <= 4; i++)
        {
            var pct = i * 25;
            var y = topMargin + chartHeight - (pct / 100.0 * chartHeight);

            ChartCanvas.Children.Add(new Line
            {
                X1 = leftMargin, Y1 = y,
                X2 = width, Y2 = y,
                Stroke = gridBrush,
                StrokeThickness = 0.5,
                StrokeDashArray = new DoubleCollection { 4, 4 },
            });

            var label = new TextBlock { Text = $"{pct}%", FontSize = 9, Foreground = labelBrush };
            Canvas.SetLeft(label, 0);
            Canvas.SetTop(label, y - 7);
            ChartCanvas.Children.Add(label);
        }

        var span = (_end - _start).TotalSeconds;
        if (_data.Count < 2 || span <= 0)
        {
            var empty = new TextBlock
            {
                Text = "Not enough data for this range yet",
                FontSize = 11,
                Foreground = labelBrush,
            };
            empty.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(empty, leftMargin + (chartWidth - empty.DesiredSize.Width) / 2);
            Canvas.SetTop(empty, topMargin + (chartHeight - empty.DesiredSize.Height) / 2);
            ChartCanvas.Children.Add(empty);
            return;
        }

        double X(DateTimeOffset t) =>
            leftMargin + Math.Clamp((t - _start).TotalSeconds / span, 0, 1) * chartWidth;
        double Y(double utilization) =>
            Math.Clamp(topMargin + chartHeight - (utilization * chartHeight), topMargin, topMargin + chartHeight);

        var sampled = Downsample(_data, Math.Max(50, (int)chartWidth));
        var sessionPoints = new PointCollection(sampled.Count);
        var weeklyPoints = new PointCollection(sampled.Count);
        foreach (var snap in sampled)
        {
            var x = X(snap.Timestamp);
            sessionPoints.Add(new Point(x, Y(snap.SessionUtilization)));
            weeklyPoints.Add(new Point(x, Y(snap.DailyUtilization)));
        }

        if (_showWeekly)
        {
            ChartCanvas.Children.Add(new Polyline
            {
                Points = weeklyPoints,
                Stroke = WeeklyBrush,
                StrokeThickness = 1.5,
                StrokeLineJoin = PenLineJoin.Round,
            });
        }

        if (_showSession)
        {
            ChartCanvas.Children.Add(new Polyline
            {
                Points = sessionPoints,
                Stroke = SessionBrush,
                StrokeThickness = 2,
                StrokeLineJoin = PenLineJoin.Round,
            });
        }

        DrawTimeLabels(labelBrush, X, topMargin + chartHeight + 4, width);
    }

    /// <summary>X-axis ticks: hours for short ranges (previously the 5h view had none), days for the week.</summary>
    private void DrawTimeLabels(Brush brush, Func<DateTimeOffset, double> x, double top, double width)
    {
        var span = _end - _start;
        var step = span <= TimeSpan.FromHours(6) ? TimeSpan.FromHours(1)
                 : span <= TimeSpan.FromHours(12) ? TimeSpan.FromHours(2)
                 : span <= TimeSpan.FromHours(30) ? TimeSpan.FromHours(4)
                 : span <= TimeSpan.FromDays(3) ? TimeSpan.FromHours(12)
                 : TimeSpan.FromDays(1);
        var format = step < TimeSpan.FromDays(1) ? "HH:mm" : "MMM d";

        // First tick: the next local-time multiple of the step after the start.
        var localStart = _start.ToLocalTime();
        var midnight = new DateTimeOffset(localStart.Date, localStart.Offset);
        var stepsSinceMidnight = Math.Ceiling((localStart - midnight) / step);
        var tick = midnight + step * stepsSinceMidnight;

        for (; tick < _end; tick += step)
        {
            var label = new TextBlock
            {
                Text = tick.ToLocalTime().ToString(format),
                FontSize = 9,
                Foreground = brush,
            };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var left = x(tick) - label.DesiredSize.Width / 2;
            if (left < 28 || left + label.DesiredSize.Width > width) continue;

            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            ChartCanvas.Children.Add(label);
        }
    }

    private static List<UsageSnapshot> Downsample(List<UsageSnapshot> data, int maxPoints)
    {
        if (data.Count <= maxPoints) return data;
        var result = new List<UsageSnapshot>(maxPoints);
        var step = (double)(data.Count - 1) / (maxPoints - 1);
        for (int i = 0; i < maxPoints; i++)
        {
            var idx = (int)Math.Round(i * step);
            result.Add(data[Math.Min(idx, data.Count - 1)]);
        }
        return result;
    }
}
