namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// A new database's name, as Settings → Databases makes one (empty, or from a backup). The same rule the MSI's Database
/// page holds a name to (installer/Package.wxs), so the administrator's scripts take it too: ASCII letters, digits and
/// underscores, not starting with a digit. Lower-cased, so "Practice" and "practice" are never two databases; short
/// enough that a restore's scratch name still fits PostgreSQL's 63 characters; not a name the backups give their own
/// scratch databases, nor one of PostgreSQL's own.
/// </summary>
public static class DatabaseNameRules
{
    /// <summary>The longest a name may be: PostgreSQL's 63, less what a restore adds for its scratch copy ("_restoring").</summary>
    public const int MaxLength = 63 - 10;

    /// <summary>The ends the backups give their scratch databases (a restore's, a restore's set-aside, a proof's).</summary>
    public static IReadOnlyList<string> ScratchSuffixes { get; } = ["_restoring", "_replaced", "_proving"];

    private static readonly string[] Reserved = ["postgres", "template0", "template1"];

    public const string RuleText = "A database's name is letters, digits and _ only, and doesn't start with a digit.";

    /// <summary>Whether <paramref name="name"/> is one of the backups' scratch databases, which no list shows.</summary>
    public static bool IsScratch(string name) =>
        ScratchSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// <paramref name="typed"/> as the new database's name, trimmed and lower-cased; a <see cref="BusinessRuleException"/>
    /// saying why when it can't be one, or when a database in <paramref name="existing"/> has it already (in any case).
    /// </summary>
    public static string NewName(string? typed, IEnumerable<string> existing)
    {
        var name = (typed ?? string.Empty).Trim().ToLowerInvariant();
        if (name.Length == 0)
        {
            throw new BusinessRuleException("Type a name for the new database.");
        }

        if (!name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') || char.IsAsciiDigit(name[0]))
        {
            throw new BusinessRuleException(RuleText);
        }

        if (name.Length > MaxLength)
        {
            throw new BusinessRuleException($"A database's name is at most {MaxLength} characters.");
        }

        if (Reserved.Contains(name) || IsScratch(name))
        {
            throw new BusinessRuleException($"{name} is a name PostgreSQL or the backups keep for themselves: choose another.");
        }

        if (existing.Any(other => string.Equals(other, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException($"There's a database named {name} already: choose another name, or open that one.");
        }

        return name;
    }
}
