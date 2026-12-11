using TinapayanRMS.Setup.Core;

namespace TinapayanRMS.Setup;

/// <summary>Setup's command line (docs/adr/0023): what IT gives it, and setup's own (--recover, --pack, a test copy's).</summary>
internal sealed record SetupOptions
{
    public bool Yes { get; init; }

    public bool Uninstall { get; init; }

    public bool Repair { get; init; }

    /// <summary>--database: the database a first install gives the app and the Recipe API.</summary>
    public string? Database { get; init; }

    /// <summary>--recipe-api (true) or --no-recipe-api (false); neither, null.</summary>
    public bool? RecipeApi { get; init; }

    public string? PostgresPassword { get; init; }

    public string? Layout { get; init; }

    /// <summary>Finish what a setup before this one left (Windows starting, or a window closed mid-install), and stop.</summary>
    public bool Recover { get; init; }

    /// <summary>Run from a copy of itself (in setup's Run folder), so an uninstall can take away setup's own copy.</summary>
    public bool FromCopy { get; init; }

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

    /// <summary>The arguments a copy of setup (the recovery task, an uninstall's copy) is given to work on this same install.</summary>
    public IReadOnlyList<string> InstanceArguments => TestInstance is null ? [] : ["--test-instance", TestInstance];

    public UnattendedRequest Request => new(Uninstall, Repair, Database, RecipeApi, PostgresPassword);

    public const string Usage = """
        TinapayanRMS-Setup.exe                         Install, update, or change TinapayanRMS on this PC, asking as it goes.
        TinapayanRMS-Setup.exe --yes [--database <name>] [--recipe-api | --no-recipe-api]
                                                       Install or update, asking nothing: a first install's database
                                                       (tinapayanrms if none is given), and whether this PC runs the Recipe API.
          --postgres-password <password>               Where someone else installed PostgreSQL 19 and no setup kept its password.
        TinapayanRMS-Setup.exe --recipe-api | --no-recipe-api --yes
                                                       Add the Recipe API to this PC, or take it off.
        TinapayanRMS-Setup.exe --repair | --uninstall [--yes]
        TinapayanRMS-Setup.exe --layout <folder>       Copy setup and every prerequisite into a folder, for a PC with no internet.
        Exit codes: 0 done, 3010 done and Windows wants a restart, 1602 cancelled, 1603 failed (and put back as it was).
        The log of each run is in %ProgramData%\TinapayanRMS\Setup\Logs.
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
        ["--recipe-api"] = options => options with { RecipeApi = true },
        ["--no-recipe-api"] = options => options with { RecipeApi = false },
        ["--recover"] = options => options with { Recover = true },
        ["--from-copy"] = options => options with { FromCopy = true },
        ["--crash"] = options => options with { Crash = true },
        ["--help"] = options => options with { Help = true },
        ["-h"] = options => options with { Help = true },
        ["/?"] = options => options with { Help = true },
        ["-?"] = options => options with { Help = true },
    };

    private static readonly Dictionary<string, Func<SetupOptions, string?, SetupOptions>> Valued = new(StringComparer.OrdinalIgnoreCase)
    {
        ["--database"] = (options, value) => options with { Database = value },
        ["--postgres-password"] = (options, value) => options with { PostgresPassword = value },
        ["--layout"] = (options, value) => options with { Layout = value },
        ["--test-instance"] = (options, value) => options with { TestInstance = value },
        ["--fail-after"] = (options, value) => options with { FailAt = value },
    };

    private static readonly string[] PackOptions = ["--pack", "--version", "--app", "--recipe-api-files", "--scripts", "--prerequisites", "--out"];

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
                if (value is null)
                {
                    problem = $"{arg} takes a value: {arg} <{arg.TrimStart('-').Replace('-', ' ')}>.";
                    return options;
                }

                options = valued(options, value);
                i++;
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
        options.FailAt is not null && options.TestInstance is null ? "--fail-after is for a test copy alone (--test-instance)."
        : options.TestInstance is { } name && (name.Length is 0 or > 20 || !name.All(char.IsAsciiLetterOrDigit)) ? "A test copy's name is letters and digits: --test-instance Test."
        : null;
}
