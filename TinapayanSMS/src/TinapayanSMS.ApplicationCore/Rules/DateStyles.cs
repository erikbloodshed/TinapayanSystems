using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>
/// The date styles a business can pick (Settings → Sales and Dates), each with the patterns that draw it: .NET's, for the app's own
/// text; Syncfusion's, for a date picker, which types back in the same pattern; and Excel's, for an export's date cells.
/// .NET's writes its separators as they are, since a plain / is the culture's own date separator, which isn't a slash
/// everywhere; month and day names are English, whatever the PC's own language.
/// </summary>
public static class DateStyles
{
    /// <summary>The styles offered, in the order the picker lists them: the business's first.</summary>
    public static IReadOnlyList<DateStyle> All { get; } = Enum.GetValues<DateStyle>();

    /// <summary>The pattern for .NET's formatting (ToString), with InvariantCulture.</summary>
    public static string FormatOf(DateStyle style) => style switch
    {
        DateStyle.DayMonthYear => "dd'/'MM'/'yyyy",
        DateStyle.YearMonthDay => "yyyy'-'MM'-'dd",
        DateStyle.MonthNameDayYear => "MMM d', 'yyyy",
        DateStyle.DayMonthNameYear => "d MMM yyyy",
        DateStyle.WeekdayMonthDayYear => "ddd MM'/'dd'/'yyyy",
        _ => "MM'/'dd'/'yyyy",
    };

    /// <summary>The pattern for a Syncfusion date picker's or grid column's Format.</summary>
    public static string PickerFormatOf(DateStyle style) => style switch
    {
        DateStyle.DayMonthYear => "dd/MM/yyyy",
        DateStyle.YearMonthDay => "yyyy-MM-dd",
        DateStyle.MonthNameDayYear => "MMM d, yyyy",
        DateStyle.DayMonthNameYear => "d MMM yyyy",
        DateStyle.WeekdayMonthDayYear => "ddd MM/dd/yyyy",
        _ => "MM/dd/yyyy",
    };

    /// <summary>
    /// What a date picker takes typed (its InputFormats), tried in order: the style's own pattern first, then the same day,
    /// month and year order written more loosely (single digits, no weekday, the month's whole name). Without them a
    /// date typed into the weekday style was refused unless its weekday was typed, and rightly.
    /// </summary>
    public static IReadOnlyList<string> PickerInputFormatsOf(DateStyle style) => style switch
    {
        DateStyle.DayMonthYear => ["dd/MM/yyyy", "d/M/yyyy", "d/M/yy"],
        DateStyle.YearMonthDay => ["yyyy-MM-dd", "yyyy-M-d", "yyyy/M/d"],
        DateStyle.MonthNameDayYear => ["MMM d, yyyy", "MMM d yyyy", "MMMM d, yyyy", "MMMM d yyyy", "M/d/yyyy"],
        DateStyle.DayMonthNameYear => ["d MMM yyyy", "d MMMM yyyy", "d/M/yyyy"],
        DateStyle.WeekdayMonthDayYear => ["ddd MM/dd/yyyy", "MM/dd/yyyy", "M/d/yyyy", "M/d/yy"],
        _ => ["MM/dd/yyyy", "M/d/yyyy", "M/d/yy"],
    };

    /// <summary>The number format of an Excel date cell.</summary>
    public static string ExcelFormatOf(DateStyle style) => style switch
    {
        DateStyle.DayMonthYear => "dd/mm/yyyy",
        DateStyle.YearMonthDay => "yyyy-mm-dd",
        DateStyle.MonthNameDayYear => "mmm d, yyyy",
        DateStyle.DayMonthNameYear => "d mmm yyyy",
        DateStyle.WeekdayMonthDayYear => "ddd mm/dd/yyyy",
        _ => "mm/dd/yyyy",
    };

    /// <summary>A day in the style: 12/08/2026.</summary>
    public static string Format(DateOnly day, DateStyle style) => day.ToString(FormatOf(style), CultureInfo.InvariantCulture);

    /// <summary>
    /// What the picker shows for a style: December 8, 2026 in it, and where only digits show, which is the month,
    /// "12/08/2026 (mm/dd/yyyy)". A month's name says so itself, and the picker's box is narrow.
    /// </summary>
    public static string LabelOf(DateStyle style)
    {
        var example = Format(new DateOnly(2026, 12, 8), style);
        return style switch
        {
            DateStyle.MonthDayYear => $"{example} (mm/dd/yyyy)",
            DateStyle.DayMonthYear => $"{example} (dd/mm/yyyy)",
            DateStyle.YearMonthDay => $"{example} (yyyy-mm-dd)",
            _ => example,
        };
    }

    /// <summary>A style the app knows; one it doesn't (a database written by a later version) refused.</summary>
    public static void EnsureValid(DateStyle style)
    {
        if (!Enum.IsDefined(style))
        {
            throw new BusinessRuleException("That date format is not one TinapayanSMS knows.");
        }
    }
}
