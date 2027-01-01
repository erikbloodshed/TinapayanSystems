using System.Globalization;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Presentation.Shared;

/// <summary>
/// How the app shows a date: in the business's style (Settings → Sales and Dates, SalesSettings.DateStyle), 12/08/2026 until it's
/// changed, whatever the PC's own date settings. The style is read as the app starts (StartupTasks), and again whenever
/// Sales Orders reads the settings, and put in use at once where Settings saves it; what's drawn next shows it. A time
/// follows as "h:mm tt". File names keep yyyy-MM-dd: a name can't hold a slash.
/// </summary>
/// <remarks>
/// One style for the whole app, as the screens, printouts and exports all show the business's: a static, as the text helpers
/// that show a date (SalesOrderText.DayText) are. A test that changes it puts it back.
/// </remarks>
public static class DateText
{
    private static int _style = (int)DateStyle.MonthDayYear;

    /// <summary>The business's style, in use now.</summary>
    public static DateStyle Style
    {
        get => (DateStyle)Volatile.Read(ref _style);
        set => Volatile.Write(ref _style, (int)value);
    }

    /// <summary>The pattern for .NET's own formatting (ToString), with InvariantCulture.</summary>
    public static string Format => DateStyles.FormatOf(Style);

    /// <summary>The pattern for a Syncfusion date picker or grid column, which types back in it too.</summary>
    public static string PickerFormat => DateStyles.PickerFormatOf(Style);

    /// <summary>What a Syncfusion date picker takes typed (InputFormats): the shown pattern, and looser ones in its order.</summary>
    public static string[] PickerInputFormats => [.. DateStyles.PickerInputFormatsOf(Style)];

    /// <summary>The number format of an Excel date cell.</summary>
    public static string ExcelFormat => DateStyles.ExcelFormatOf(Style);

    /// <summary>12/08/2026.</summary>
    public static string Of(DateOnly day) => DateStyles.Format(day, Style);

    /// <summary>12/08/2026, the day of a moment.</summary>
    public static string Of(DateTime at) => Of(DateOnly.FromDateTime(at));

    /// <summary>12/08/2026 9:12 AM.</summary>
    public static string WithTime(DateTime at) => $"{Of(at)} {TimeOf(at)}";

    /// <summary>9:12 AM.</summary>
    public static string TimeOf(DateTime at) => at.ToString("h:mm tt", CultureInfo.CurrentCulture);
}
