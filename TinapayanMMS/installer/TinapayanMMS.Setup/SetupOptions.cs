using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup;

/// <summary>Setup's command line (docs/adr/0031): what IT gives it, and setup's own (--recover, --pack, a test copy's).</summary>
internal sealed record SetupOptions
{
    public bool Yes { get; init; }

    public bool Uninstall { get; init; }

    public bool Repair { get; init; }

    /// <summary>--server, or --workstation with the server's PC.</summary>
    public string? Role { get; init; }

    public string? ServerAddress { get; init; }

    public string? Fingerprint { get; init; }

    public string? PostgresPassword { get; init; }

    public string? Layout { get; init; }

    /// <summary>Finish what a setup before this one left (Windows starting, or a window closed mid-install), and stop.</summary>
    public bool Recover { get; init; }

    /// <summary>Run from a copy of itself in the temp folder, so an uninstall can take away setup's own copy.</summary>
    public bool FromTemp { get; init; }

    public string? TestInstance { get; init; }

    /// <summary>A test copy's fault: setup fails at this point (or stops dead, with --crash), to try its rollback for real.</summary>
    public string? FailAt { get; init; }

    public bool Crash { get; init; }

    public bool Help { get; init; }

    /// <summary>Build-Installer's: the parts to append to this exe, and the setup to write.</summary>
    public Dictionary<string, string> Pack { get; } = new(StringComparer.Ordinal);

    public bool Packing => Pack.ContainsKey("--out");

    /// <summary>Nobody's asked anything: IT's runs, the recovery task's.</summary>
    public bool Unattended => Yes || Recover;

    public InstallIdentity Identity => TestInstance is null ? InstallIdentity.Shop : InstallIdentity.ForTest(TestInstance);

    /// <summary>The arguments a copy of setup (the recovery task, a temp copy) is given to work on this same install.</summary>
    public IReadOnlyList<string> InstanceArguments => TestInstance is null ? [] : ["--test-instance", TestInstance];

    public UnattendedRequest Request => new(Uninstall, Repair, Role, ServerAddress, Fingerprint, PostgresPassword);

    public const string Usage = """
        TinapayanMMS-Setup.exe                         Install, update, or change TinapayanMMS on this PC, asking as it goes.
        TinapayanMMS-Setup.exe --server --yes          The server's PC, asking nothing.
        TinapayanMMS-Setup.exe --workstation <pc> [--fingerprint <fingerprint>] --yes
                                                       A workstation reaching MMS Server on <pc>, asking nothing.
          --postgres-password <password>               Where someone else installed PostgreSQL 19 and no setup kept its password.
        TinapayanMMS-Setup.exe --repair | --uninstall [--yes]
        TinapayanMMS-Setup.exe --layout <folder>       Copy setup and every prerequisite into a folder, for a PC with no internet.
        Exit codes: 0 done, 3010 done and Windows wants a restart, 1602 cancelled, 1603 failed (and put back as it was).
        The log of each run is in %ProgramData%\TinapayanMMS\Setup\Logs.
        """;

    // Switches on their own, and the ones taking a value: how each sets the options.
    private static readonly Dictionary<string, Func<SetupOptions, SetupOptions>> Flags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["--yes"] = options => options with { Yes = true },
        ["--quiet"] = options => options with { Yes = true },
        ["/quiet"] = options => options with { Yes = true },
        ["/passive"] = options => options with { Yes = true },
        ["--uninstall"] = options => options with { Uninstall = true },
        ["/uninstall"] = options => options with { Uninstall = true },
        ["--repair"] = options => options with { Repair = true },
        ["/repair"] = options => options with { Repair = true },
        ["--server"] = options => options with { Role = "server" },
        ["--recover"] = options => options with { Recover = true },
        ["--from-temp"] = options => options with { FromTemp = true },
        ["--crash"] = options => options with { Crash = true },
        ["--help"] = options => options with { Help = true },
        ["-h"] = options => options with { Help = true },
        ["/?"] = options => options with { Help = true },
        ["-?"] = options => options with { Help = true },
    };

    private static readonly Dictionary<string, Func<SetupOptions, string?, SetupOptions>> Valued = new(StringComparer.OrdinalIgnoreCase)
    {
        ["--workstation"] = (options, value) => options with { Role = "workstation", ServerAddress = value },
        ["--fingerprint"] = (options, value) => options with { Fingerprint = value },
        ["--postgres-password"] = (options, value) => options with { PostgresPassword = value },
        ["--layout"] = (options, value) => options with { Layout = value },
        ["--test-instance"] = (options, value) => options with { TestInstance = value },
        ["--fail-after"] = (options, value) => options with { FailAt = value },
    };

    private static readonly string[] PackOptions = ["--pack", "--version", "--app", "--server-files", "--scripts", "--prerequisites", "--out"];

    public static SetupOptions Parse(IReadOnlyList<string> args, out string? problem)
    {
        problem = null;
        var options = new SetupOptions();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            var value = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
            if (Flags.TryGetValue(arg, out var flag))
            {
                options = flag(options);
            }
            else if (Valued.TryGetValue(arg, out var valued))
            {
                options = valued(options, value);
                i += value is null ? 0 : 1;
            }
            else if (PackOptions.Contains(arg, StringComparer.Ordinal))
            {
                options.Pack[arg] = arg == "--pack" ? "" : value ?? "";
                i += arg == "--pack" || value is null ? 0 : 1;
            }
            else
            {
                problem = $"\"{arg}\" isn't something setup takes.";
                return options;
            }
        }

        problem = Problem(options);
        return options;
    }

    private static string? Problem(SetupOptions options) =>
        options.Role == "workstation" && options.ServerAddress is null ? "--workstation takes the server's PC: --workstation office-pc."
        : options.FailAt is not null && options.TestInstance is null ? "--fail-after is for a test copy of the server alone (--test-instance)."
        : options.TestInstance is { } name && (name.Length is 0 or > 20 || !name.All(char.IsAsciiLetterOrDigit)) ? "A test copy's name is letters and digits: --test-instance Test."
        : null;
}
