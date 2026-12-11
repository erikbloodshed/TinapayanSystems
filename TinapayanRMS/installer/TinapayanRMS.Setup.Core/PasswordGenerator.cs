using System.Security.Cryptography;

namespace TinapayanRMS.Setup.Core;

/// <summary>
/// The postgres account's password when setup installs PostgreSQL itself (docs/adr/0023): 32 letters and digits from
/// the alphabet Setup-Database.ps1 gives the tinapayanrms role, without the ones that read alike (I, l, O, o, 0, 1), so
/// it needs no quoting on a command line, in SQL or in pgpass.conf, and can be read off the screen.
/// </summary>
public static class PasswordGenerator
{
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    public const int Length = 32;

    /// <summary>Each character drawn from the alphabet with the same chance, by the system's cryptographic generator.</summary>
    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);
}
