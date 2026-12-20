using System.Globalization;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// A numbered form's number (docs/adr/0024): its series, its year and its place in the year, PO-2026-0001. An order's
/// receiving and returns have none of their own: they are lines on it (docs/adr/0045).
/// </summary>
public static class FormNumbers
{
    public const string PurchaseOrders = "PO";
    public const string Requisitions = "MRS";
    public const string Releases = "MIS";
    public const string StoresReturns = "RTS";
    public const string Wastage = "WR";
    public const string Adjustments = "ADJ";
    public const string CountSheets = "CS";
    public const string Transfers = "ST";
    public const string MaterialTransfers = "MT";
    public const string Returns = "RTN";

    public static string Of(string series, int year, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{series}-{year}-{number:0000}");
}
