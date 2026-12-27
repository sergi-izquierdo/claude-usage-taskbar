using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ClaudeUsageTaskbar.Converters;

/// <summary>
/// Splits a 0..1 fraction across two star-sized grid columns, used to place the
/// pace marker on a usage bar. ConverterParameter "remainder" yields 1 - fraction.
/// </summary>
public class FractionToStarConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var fraction = value is double d && !double.IsNaN(d) ? Math.Clamp(d, 0, 1) : 0;
        if (parameter as string == "remainder") fraction = 1 - fraction;
        return new GridLength(fraction, GridUnitType.Star);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
