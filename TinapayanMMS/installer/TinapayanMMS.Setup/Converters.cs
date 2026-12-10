using System.Globalization;
using System.Windows;
using System.Windows.Data;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup;

/// <summary>A page's panel shows on its page alone: the parameter is the page's name.</summary>
internal sealed class PageVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is SetupPage page && string.Equals(page.ToString(), parameter as string, StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Shown when there's something: true, or a value that isn't null or empty. "Not" as the parameter turns it round.</summary>
internal sealed class Shown : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var something = value switch
        {
            null => false,
            bool flag => flag,
            string text => text.Length > 0,
            _ => true,
        };
        return something != string.Equals(parameter as string, "Not", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>
/// The This PC and Change pages' choices in words: the role or the change's title, or, with "Detail" as the parameter, the
/// line under it.
/// </summary>
internal sealed class ChoiceText : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var detail = string.Equals(parameter as string, "Detail", StringComparison.Ordinal);
        return value switch
        {
            PcRole.Workstation => detail ? "The app, for the shop's people, reaching MMS Server on the server's PC." : "A workstation",
            PcRole.Server => detail ? "MMS Server, PostgreSQL 19 with pgAdmin, and the app. The shop's data is kept on this PC." : "The server's PC",
            SetupAction.AddServer => detail ? "MMS Server, PostgreSQL 19 and pgAdmin come onto this PC, and the shop's data is kept here." : "Make this PC the server's PC",
            SetupAction.RemoveServer => detail ? "MMS Server is taken off; the shop's data stays in PostgreSQL. The app reaches another server's PC." : "Stop being the server's PC",
            SetupAction.ChangeAddress => detail ? "The app on this PC reaches MMS Server on another PC." : "Change the server's address",
            SetupAction.Repair => detail ? "Every file of TinapayanMMS put back as installed, its settings kept." : "Repair",
            SetupAction.Uninstall => detail ? "TinapayanMMS goes. PostgreSQL, .NET and the shop's data stay." : "Uninstall",
            _ => value?.ToString() ?? "",
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>
/// The Done page's note on where the postgres password is kept, on its own: shown when there's a note, and no password
/// made by setup, whose panel holds the note then.
/// </summary>
internal sealed class NoteAlone : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && values[0] is string { Length: > 0 } && values[1] is not string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => [];
}
