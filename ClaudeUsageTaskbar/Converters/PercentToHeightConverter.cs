using System;
using System.Globalization;
using System.Windows.Data;

namespace ClaudeUsageTaskbar.Converters;

public class PercentToHeightConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int percent) return Math.Max(1, percent * 0.45);
        return 1.0;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
