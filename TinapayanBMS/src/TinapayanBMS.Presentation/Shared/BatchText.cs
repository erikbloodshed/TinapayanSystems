using System.Globalization;

namespace TinapayanBMS.Presentation.Shared;

/// <summary>How many batches, as the screens and the printout say it: "2½ batches", "1 batch", "½ batch".</summary>
public static class BatchText
{
    public static string Of(decimal batches)
    {
        var whole = (int)decimal.Truncate(batches);
        var count = (whole, batches > whole) switch
        {
            (0, true) => "½",
            (_, true) => $"{whole.ToString(CultureInfo.CurrentCulture)}½",
            _ => whole.ToString(CultureInfo.CurrentCulture),
        };
        return $"{count} {(batches <= 1m ? "batch" : "batches")}";
    }
}
