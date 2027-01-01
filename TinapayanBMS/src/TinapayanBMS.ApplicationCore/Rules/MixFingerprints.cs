using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// A short fingerprint of a mix's recipe in TinapayanRMS (its ingredients and their grams a batch), kept on each pack as it's
/// weighed, so the Packs screen can tell when the mix has changed in RMS since: a pack is a snapshot, and its grams are
/// those of the recipe it was weighed to.
/// </summary>
public static class MixFingerprints
{
    /// <summary>The fingerprint's length, in hex digits.</summary>
    public const int Length = 16;

    /// <summary>The fingerprint of <paramref name="lines"/>, whatever order they come in.</summary>
    public static string Of(IEnumerable<(int IngredientId, decimal Grams)> lines)
    {
        var text = string.Join(";", lines
            .OrderBy(l => l.IngredientId).ThenBy(l => l.Grams)
            .Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.IngredientId}:{l.Grams.ToString("0.####", CultureInfo.InvariantCulture)}")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..Length];
    }

    /// <summary>
    /// What the Packs screen says of a pack weighed to <paramref name="weighed"/>, the mix now at <paramref name="now"/>:
    /// null when it's unchanged, or when the pack has no fingerprint (weighed before they were kept, or no RMS mix).
    /// </summary>
    public static string? ChangeOf(string? weighed, string? now) => weighed switch
    {
        null => null,
        _ when now is null => "Its mix is no longer in TinapayanRMS.",
        _ when now != weighed => "Its mix has changed in TinapayanRMS since it was weighed: check it against the recipe before it is used.",
        _ => null,
    };
}
