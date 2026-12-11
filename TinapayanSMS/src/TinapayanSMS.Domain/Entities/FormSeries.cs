namespace TinapayanSMS.Domain.Entities;

/// <summary>
/// A numbered form's series: the next number of a year's sales orders (SO). Numbers are issued in sequence with no gaps:
/// one is taken in the same transaction as the record it's for, under the row's lock. TinapayanBMS's.
/// </summary>
public sealed class FormSeries
{
    public const int SeriesMaxLength = 4;

    public string Series { get; set; } = string.Empty;

    public int Year { get; set; }

    public int Next { get; set; } = 1;
}
