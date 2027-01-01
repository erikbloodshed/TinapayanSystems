using Tinapayan.Shared.Core.Rules;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// A new database's name, as Settings → Databases makes one (empty, or from a backup). The same rule the MSI's Database
/// page holds a name to (installer/Package.wxs), so the administrator's scripts take it too: ASCII letters, digits and
/// underscores, not starting with a digit. Lower-cased, so "Practice" and "practice" are never two databases; short
/// enough that a restore's scratch name still fits PostgreSQL's 63 characters; not a name the backups give their own
/// scratch databases or setup its copy, nor one of PostgreSQL's own, nor one starting as the tests' databases do.
/// </summary>
public static class DatabaseNameRules
{
    /// <summary>The longest a name may be: PostgreSQL's 63, less what a restore adds for its scratch copy ("_rms_restoring").</summary>
    public const int MaxLength = 63 - 14;

    /// <summary>The ends the backups give their scratch databases (a restore's, a restore's set-aside, a proof's).</summary>
    public static IReadOnlyList<string> ScratchSuffixes { get; } = ["_restoring", "_replaced", "_proving"];

    private static readonly string[] Reserved = ["postgres", "template0", "template1"];

    public const string RuleText = "A database's name is letters, digits and _ only, and does not start with a digit.";

    /// <summary>
    /// Whether <paramref name="name"/> is one of the backups' scratch databases, or the copy of the business's database setup
    /// keeps while it updates, which no list shows.
    /// </summary>
    public static bool IsScratch(string name) =>
        ScratchSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) || IsSetupCopy(name);

    /// <summary>
    /// Whether <paramref name="name"/> is the copy of the business's database setup keeps while it updates
    /// (&lt;database&gt;_setup_&lt;date&gt;_&lt;time&gt;, dropped once the update is kept): as setup's own rule has it, which
    /// Setup.Tests checks against this.
    /// </summary>
    public static bool IsSetupCopy(string name)
    {
        // _setup_, then the date and time it was made: yyyyMMdd_HHmmss, 22 characters in all.
        if (name.Length < 22)
        {
            return false;
        }

        var end = name.AsSpan(name.Length - 22);
        return end.StartsWith("_setup_", StringComparison.OrdinalIgnoreCase) && !end[7..15].ContainsAnyExceptInRange('0', '9')
            && end[15] == '_' && !end[16..].ContainsAnyExceptInRange('0', '9');
    }

    /// <summary>
    /// The starts of the names the tests and the benchmarks give their databases (tinapayanrms_test_infrastructure,
    /// tinapayanrms_bench_read_…): copies of the app's data on a developer's server, which its lists leave out.
    /// </summary>
    public static IReadOnlyList<string> TestPrefixes { get; } = ["tinapayanrms_test_", "tinapayanrms_bench_"];

    /// <summary>Whether <paramref name="name"/> is a database of the tests' or the benchmarks', which the app's lists leave out.</summary>
    public static bool IsTests(string name) =>
        TestPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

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
            throw new BusinessRuleException($"{name} is a name PostgreSQL, the backups or setup keep for themselves: choose another.");
        }

        // A database made under one of these would be left out of the lists, as the tests' are.
        if (IsTests(name))
        {
            throw new BusinessRuleException($"{name} starts as the application's tests' databases do, which the application keeps out of its lists: choose another.");
        }

        if (existing.Any(other => string.Equals(other, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException($"There is a database named {name} already: choose another name, or open that one.");
        }

        return name;
    }
}
