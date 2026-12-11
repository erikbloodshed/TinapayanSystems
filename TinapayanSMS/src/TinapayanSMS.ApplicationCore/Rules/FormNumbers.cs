using System.Globalization;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>The numbered forms' numbers: SO-2026-0001, as TinapayanBMS numbers its own (PS-, BS-).</summary>
public static class FormNumbers
{
    /// <summary>The sales orders' series.</summary>
    public const string SalesOrders = "SO";

    /// <summary>"SO-2026-0001": the series, the year and the number, at least four places.</summary>
    public static string Of(string series, int year, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{series}-{year}-{number:0000}");
}
