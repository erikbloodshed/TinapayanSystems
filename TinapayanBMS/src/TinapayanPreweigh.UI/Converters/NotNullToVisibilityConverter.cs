using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TinapayanPreweigh.UI.Converters;

/// <summary>Shows an element only while its value is set, e.g. a note bound to text that is null while there's nothing to say. From TinapayanRMS.</summary>
public sealed class NotNullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
