namespace Tinapayan.Shared.Setup;

/// <summary>
/// The lines of PostgreSQL's pg_hba.conf that let an app's role in from the shop's other PCs (the repository's docs/adr/0005):
/// from the PC's own subnets, encrypted, with its password. Two for each app that's let in, so one app's are taken away
/// without the others', and any other role, postgres among them, is still let in from the PC itself alone.
/// </summary>
public static class NetworkAccessRules
{
    /// <summary>The end of a line setup wrote, which says what it's for and whose it is.</summary>
    private const string Mark = "# The shop's other PCs, by its setup";

    // The PC's own subnets, which PostgreSQL on Windows takes for its IPv4 ones alone, and IPv6's addresses of one network
    // (link-local), which is what Windows often finds a PC of that network by first, from its name.
    private static readonly string[] From = ["samenet", "fe80::/10"];

    /// <summary>What pg_hba_file_rules answers, as SQL, of how many of setup's lines for the role PostgreSQL has read.</summary>
    public static string CountSql(string role) =>
        $"count(*) FILTER (WHERE type = 'hostssl' AND user_name = '{{{role}}}' AND address IN ('samenet', 'fe80::'))";

    /// <summary>How many lines let a role in.</summary>
    public static int LineCount => From.Length;

    public static IReadOnlyList<string> Lines(string role) => [.. From.Select(from => $"hostssl all {role} {from} scram-sha-256 {Mark}")];

    /// <summary>Whether the file lets the role in from other PCs, by a line of setup's.</summary>
    public static bool LetsIn(string? file, string role) => LinesOf(file).Intersect(Lines(role), StringComparer.Ordinal).Any();

    /// <summary>Whether the file lets any app's role in from other PCs, by a line of setup's.</summary>
    public static bool LetsAnyIn(string? file) => LinesOf(file).Any(line => line.EndsWith(Mark, StringComparison.Ordinal));

    /// <summary>The file with the role's lines last, those it hasn't already, and its other lines as they were.</summary>
    public static string With(string file, string role)
    {
        var end = file.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var missing = Lines(role).Except(LinesOf(file), StringComparer.Ordinal).ToList();
        return missing.Count == 0 ? file
            : file + (file.Length == 0 || file.EndsWith('\n') ? "" : end) + string.Concat(missing.Select(line => line + end));
    }

    /// <summary>The file without the role's lines, its other lines as they were.</summary>
    public static string Without(string file, string role)
    {
        var lines = Lines(role);
        return string.Join('\n', file.Split('\n').Where(line => !lines.Contains(line.Trim(), StringComparer.Ordinal)));
    }

    private static IEnumerable<string> LinesOf(string? file) => (file ?? "").Split('\n').Select(line => line.Trim());
}
