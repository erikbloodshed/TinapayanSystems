using System.Security.Cryptography;

namespace TinapayanMMS.Setup.Core;

/// <summary>
/// The postgres account's password when setup installs PostgreSQL itself (docs/adr/0029): 32 letters and digits from
/// the alphabet Setup-Database.ps1 gives the tinapayanmms role, without the ones that read alike (I, l, O, o, 0, 1), so
/// it needs no quoting on a command line, in SQL or in pgpass.conf, and can be read off the screen.
/// </summary>
public static class PasswordGenerator
{
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    public const int Length = 32;

    public static string New()
    {
        // A byte at or over the largest multiple of the alphabet's size is drawn again, so every character is as likely.
        var limit = 256 - (256 % Alphabet.Length);
        var password = new char[Length];
        var bytes = new byte[Length * 2];
        using var random = RandomNumberGenerator.Create();
        var filled = 0;
        while (filled < Length)
        {
            random.GetBytes(bytes);
            foreach (var b in bytes)
            {
                if (b < limit && filled < Length)
                {
                    password[filled++] = Alphabet[b % Alphabet.Length];
                }
            }
        }

        return new string(password);
    }
}
