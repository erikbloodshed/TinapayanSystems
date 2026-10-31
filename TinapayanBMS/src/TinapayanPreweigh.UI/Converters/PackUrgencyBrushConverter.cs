using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using TinapayanPreweigh.ApplicationCore.Rules;

namespace TinapayanPreweigh.UI.Converters;

/// <summary>
/// A pack's urgency as a brush: <see cref="Expired"/>, <see cref="DueSoon"/>, or <see cref="Otherwise"/>. App.xaml makes one
/// for a use-by cell's background and one for its text, from the palette's error and warning tokens.
/// </summary>
public sealed class PackUrgencyBrushConverter : IValueConverter
{
    public Brush Expired { get; set; } = Brushes.Transparent;

    public Brush DueSoon { get; set; } = Brushes.Transparent;

    public Brush Otherwise { get; set; } = Brushes.Transparent;

    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        PackUrgency.Expired => Expired,
        PackUrgency.DueSoon => DueSoon,
        _ => Otherwise,
    };

    public object ConvertBack(object? value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
