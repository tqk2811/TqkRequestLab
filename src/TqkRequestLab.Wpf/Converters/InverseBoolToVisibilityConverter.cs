using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TqkRequestLab.Wpf.Converters;

/// <summary>true thì ẩn (<see cref="Visibility.Collapsed"/>), còn lại hiện.</summary>
public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility v && v != Visibility.Visible;
}
