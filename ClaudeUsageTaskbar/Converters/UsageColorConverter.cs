using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Converters;

public class UsageColorConverter : IValueConverter
{
    private static readonly SolidColorBrush Green = new(Color.FromRgb(0x4C, 0xC3, 0x8A));
    private static readonly SolidColorBrush Yellow = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush Red = new(Color.FromRgb(0xE7, 0x4C, 0x3C));

    static UsageColorConverter()
    {
        Green.Freeze();
        Yellow.Freeze();
        Red.Freeze();
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double utilization) return Green;
        return UsageSnapshot.GetUsageLevel(utilization) switch
        {
            UsageLevel.Yellow => Yellow,
            UsageLevel.Red => Red,
            _ => Green,
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
