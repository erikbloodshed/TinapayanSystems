namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A numbered form's series for a year (docs/adr/0024-numbered-forms-and-approvals.md): the next number of the year's
/// purchase orders (PO), material transfers (MT) and the rest. One is taken in the same transaction as the form it's for, under the
/// row's lock, so numbers run without gaps. TinapayanSMS's.
/// </summary>
public sealed class FormSeries
{
    public const int SeriesMaxLength = 4;

    public string Series { get; set; } = string.Empty;

    public int Year { get; set; }

    public int Next { get; set; } = 1;
}
