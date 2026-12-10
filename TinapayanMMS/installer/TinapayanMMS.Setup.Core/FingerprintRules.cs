using System.Globalization;
using System.Security.Cryptography;

namespace TinapayanMMS.Setup.Core;

/// <summary>
/// A certificate's fingerprint as MMS shows and pins it (docs/adr/0003): its SHA-256, as upper-case hex pairs joined by
/// colons. ApplicationCore's FingerprintRules on .NET Standard, which the setup's window runs on: SetupFindsTheServerTests
/// checks the two agree on MMS Server's own certificate.
/// </summary>
public static class FingerprintRules
{
    public static string Of(byte[] rawCertificate)
    {
        using var sha256 = SHA256.Create();
        return string.Join(":", sha256.ComputeHash(rawCertificate).Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
    }

    /// <summary>Whether two fingerprints are the same, however they were typed: colons, spaces and case aside.</summary>
    public static bool Same(string? first, string? second) =>
        first is not null && second is not null && Plain(first).Length > 0 && string.Equals(Plain(first), Plain(second), StringComparison.Ordinal);

    private static string Plain(string fingerprint) =>
        new([.. fingerprint.Where(Uri.IsHexDigit).Select(char.ToUpperInvariant)]);
}
