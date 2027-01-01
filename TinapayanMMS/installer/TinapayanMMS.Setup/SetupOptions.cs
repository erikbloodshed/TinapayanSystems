using Tinapayan.Shared.Setup.Terminal;

namespace TinapayanMMS.Setup;

/// <summary>Setup's command line (docs/adr/0031): what every app's setup takes, and which PC of the business's this one is.</summary>
internal sealed record SetupOptions : SetupCommandLine
{
    /// <summary>--server, or --workstation with the server's PC.</summary>
    public string? Role { get; init; }

    public string? ServerAddress { get; init; }

    public string? Fingerprint { get; init; }

    public UnattendedRequest Request => new(Uninstall, Repair, Role, ServerAddress, Fingerprint, PostgresPassword);

    public override string Usage => """
        TinapayanMMS-Setup.exe                         Install, update, or change TinapayanMMS on this computer, asking each question in turn.
        TinapayanMMS-Setup.exe --server --yes          The server's computer, without questions.
        TinapayanMMS-Setup.exe --workstation <pc> [--fingerprint <fingerprint>] --yes
                                                       A workstation reaching MMS Server on <pc>, without questions.
          --postgres-password <password>               Where another person installed PostgreSQL 19 and no setup kept its password.
        TinapayanMMS-Setup.exe --repair | --uninstall [--yes]
        TinapayanMMS-Setup.exe --layout <folder>       Copy setup and every prerequisite into a folder, for a computer with no internet.
        Exit codes: 0 done, 3010 done and Windows requires a restart, 1602 cancelled, 1603 failed (and restored to its previous state).
        The log of each run is in %ProgramData%\TinapayanMMS\Setup\Logs.
        """;

    public static SetupOptions Parse(IReadOnlyList<string> args, out string? problem) =>
        Parse(new SetupOptions { App = TinapayanMMSApp.Description }, args, out problem);

    protected override IReadOnlyList<string> OwnValued => ["--workstation", "--fingerprint"];

    protected override SetupCommandLine? WithOwn(string flag) =>
        string.Equals(flag, "--server", StringComparison.OrdinalIgnoreCase) ? this with { Role = "server" } : null;

    protected override SetupCommandLine WithOwn(string flag, string value) =>
        string.Equals(flag, "--workstation", StringComparison.OrdinalIgnoreCase)
            ? this with { Role = "workstation", ServerAddress = value }
            : this with { Fingerprint = value };
}
