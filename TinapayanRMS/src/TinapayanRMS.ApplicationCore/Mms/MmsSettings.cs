using Tinapayan.Shared.Core.Interfaces;

namespace TinapayanRMS.ApplicationCore.Mms;

/// <summary>
/// Where MMS Server is, this app's key, and the fingerprint of the certificate it's trusted by, kept in each Windows user's
/// view state on each PC. With no address there are no prices to take from it, and nothing of it shows.
/// </summary>
/// <param name="Address">Its address, as https://office-pc:5292; null when the link is off.</param>
/// <param name="Key">The key made in TinapayanMMS's Settings → Server, under Connected Apps, to read the price list.</param>
/// <param name="Fingerprint">Its certificate's, as accepted here the first time; null until then.</param>
public sealed record MmsSettings(string? Address, string? Key, string? Fingerprint = null)
{
    /// <summary>Its key in the view state: the address, the key and the fingerprint, in that order, empty for none.</summary>
    public const string ViewStateKey = "mms-server";

    public static MmsSettings Off { get; } = new(null, null);

    public bool IsOn => !string.IsNullOrWhiteSpace(Address);

    public static MmsSettings ReadFrom(IViewStateStore viewState) =>
        viewState.ReadList(ViewStateKey) is [var address, var key, var fingerprint] ? new(Kept(address), Kept(key), Kept(fingerprint)) : Off;

    public void WriteTo(IViewStateStore viewState) =>
        viewState.WriteList(ViewStateKey, IsOn ? [Address!, Key ?? string.Empty, Fingerprint ?? string.Empty] : []);

    private static string? Kept(string text) => text.Length == 0 ? null : text;
}
