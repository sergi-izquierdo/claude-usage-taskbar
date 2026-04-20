using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Views;

public partial class UsageChart : System.Windows.Controls.UserControl
{
    private static readonly SolidColorBrush SessionBrush = new(Color.FromRgb(0x8B, 0x5C, 0xF6));
    private static readonly SolidColorBrush WeeklyBrush = new(Color.FromRgb(0xA7, 0x8B, 0xFA));
    private static readonly SolidColorBrush GridLineBrush = new(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush LabelBrush = new(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));

    static UsageChart()
    {
        SessionBrush.Freeze();
        WeeklyBrush.Freeze();
        GridLineBrush.Freeze();
        LabelBrush.Freeze();
    }

    private List<UsageSnapshot>? _data;

    public UsageChart()
    {
        InitializeComponent();
    }

    public void SetData(List<UsageSnapshot> snapshots)
    {
        _data = snapshots;
        DrawChart();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => DrawChart();
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => DrawChart();

    private void DrawChart()
    {
        ChartCanvas.Children.Clear();
        if (_data == null || _data.Count < 2) return;

        var width = ChartCanvas.ActualWidth;
        var height = ChartCanvas.ActualHeight;
        if (width <= 0 || height <= 0) return;

        const double leftMargin = 32;
        const double bottomMargin = 20;
        const double topMargin = 4;
        var chartWidth = width - leftMargin;
        var chartHeight = height - bottomMargin - topMargin;

        // Downsample to ~200 points max
        var sampled = Downsample(_data, 200);
        if (sampled.Count < 2) return;

        var minTime = sampled[0].Timestamp;
        var maxTime = sampled[^1].Timestamp;
        var timeSpan = (maxTime - minTime).TotalSeconds;
        if (timeSpan <= 0) return;

        // Grid lines at 0%, 25%, 50%, 75%, 100%
        for (int i = 0; i <= 4; i++)
        {
            var pct = i * 25;
            var y = topMargin + chartHeight - (pct / 100.0 * chartHeight);

            var gridLine = new Line
            {
                X1 = leftMargin, Y1 = y,
                X2 = width, Y2 = y,
                Stroke = GridLineBrush,
                StrokeThickness = 0.5,
                StrokeDashArray = new DoubleCollection { 4, 4 },
            };
            ChartCanvas.Children.Add(gridLine);

            var label = new TextBlock
            {
                Text = $"{pct}%",
                FontSize = 9,
                Foreground = LabelBrush,
            };
            Canvas.SetLeft(label, 0);
            Canvas.SetTop(label, y - 7);
            ChartCanvas.Children.Add(label);
        }

        // Build polylines
        var sessionPoints = new PointCollection();
        var weeklyPoints = new PointCollection();

        foreach (var snap in sampled)
        {
            var x = leftMargin + ((snap.Timestamp - minTime).TotalSeconds / timeSpan * chartWidth);
            var sessionY = topMargin + chartHeight - (snap.SessionUtilization * chartHeight);
            var weeklyY = topMargin + chartHeight - (snap.DailyUtilization * chartHeight);

            sessionPoints.Add(new System.Windows.Point(x, Math.Max(topMargin, Math.Min(topMargin + chartHeight, sessionY))));
            weeklyPoints.Add(new System.Windows.Point(x, Math.Max(topMargin, Math.Min(topMargin + chartHeight, weeklyY))));
        }

        // Weekly line (behind, thicker)
        ChartCanvas.Children.Add(new Polyline
        {
            Points = weeklyPoints,
            Stroke = WeeklyBrush,
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
        });

        // Session line (front, brighter)
        ChartCanvas.Children.Add(new Polyline
        {
            Points = sessionPoints,
            Stroke = SessionBrush,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
        });

        // Date labels on X axis
        var localMin = minTime.ToLocalTime();
        var labelTime = new DateTimeOffset(localMin.Date.AddDays(1), localMin.Offset);

        while (labelTime < maxTime)
        {
            var x = leftMargin + ((labelTime - minTime).TotalSeconds / timeSpan * chartWidth);
            var dateLabel = new TextBlock
            {
                Text = labelTime.LocalDateTime.ToString("MMM d"),
                FontSize = 9,
                Foreground = LabelBrush,
            };
            Canvas.SetLeft(dateLabel, x - 14);
            Canvas.SetTop(dateLabel, topMargin + chartHeight + 4);
            ChartCanvas.Children.Add(dateLabel);

            labelTime = labelTime.AddDays(1);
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
