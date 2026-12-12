namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>Setup's command line (the repository's docs/adr/0003): what IT gives it, and setup's own (--recover, --pack, a test copy's).</summary>
internal sealed record SetupOptions
{
    /// <summary>The app this setup installs.</summary>
    public required AppDescription App { get; init; }

    public bool Yes { get; init; }

    public bool Uninstall { get; init; }

    public bool Repair { get; init; }

    /// <summary>--database: the database a first install gives the app and the app's API.</summary>
    public string? Database { get; init; }

    /// <summary>The API's switch, --recipe-api say (true), or its --no- one (false); neither, null.</summary>
    public bool? Api { get; init; }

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

    public InstallIdentity Identity => TestInstance is null ? InstallIdentity.Shop(App) : InstallIdentity.ForTest(App, TestInstance);

    /// <summary>The arguments a copy of setup (the recovery task, an uninstall's copy) is given to work on this same install.</summary>
    public IReadOnlyList<string> InstanceArguments => TestInstance is null ? [] : ["--test-instance", TestInstance];

    public UnattendedRequest Request => new(Uninstall, Repair, Database, Api, PostgresPassword);

    /// <summary>What setup takes, for --help: the API's part only for an app with one.</summary>
    public static string UsageOf(AppDescription app)
    {
        var exe = $"{app.Name}-Setup.exe";
        var gap = new string(' ', 47);
        var api = app.Api is { } described ? $" [--{described.Switch} | --no-{described.Switch}]" : "";
        var lines = new List<string>
        {
            $"{exe,-46} Install, update, or change {app.Name} on this PC, asking as it goes.",
            $"{exe} --yes [--database <name>]{api}",
            $"{gap}Install or update, asking nothing: a first install's database",
            $"{gap}({app.Database} if none is given){(app.Api is null ? "." : $", and whether this PC runs the {app.Api.Title}.")}",
            $"{"  --postgres-password <password>",-46} Where someone else installed PostgreSQL 19 and no setup kept its password.",
        };
        if (app.Api is { } offered)
        {
            lines.Add($"{exe} --{offered.Switch} | --no-{offered.Switch} --yes");
            lines.Add($"{gap}Add the {offered.Title} to this PC, or take it off.");
        }

        lines.AddRange(
        [
            $"{exe} --repair | --uninstall [--yes]",
            $"{exe + " --layout <folder>",-46} Copy setup and every prerequisite into a folder, for a PC with no internet.",
            "Exit codes: 0 done, 3010 done and Windows wants a restart, 1602 cancelled, 1603 failed (and put back as it was).",
            $@"The log of each run is in %ProgramData%\{app.Name}\Setup\Logs.",
        ]);
        return string.Join('\n', lines);
    }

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

    private static readonly string[] PackOptions = ["--pack", "--version", "--app", "--service-files", "--scripts", "--prerequisites", "--out"];

    public static SetupOptions Parse(AppDescription app, IReadOnlyList<string> args, out string? problem)
    {
        problem = null;
        var options = new SetupOptions { App = app };
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            var value = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
            if (Flags.TryGetValue(arg, out var flag))
            {
                options = flag(options);
            }
            else if (app.Api is { } api && ApiSwitch(api, arg) is { } wanted)
            {
                options = options with { Api = wanted };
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

    private static bool? ApiSwitch(ApiDescription api, string arg) =>
        string.Equals(arg, $"--{api.Switch}", StringComparison.OrdinalIgnoreCase) ? true
        : string.Equals(arg, $"--no-{api.Switch}", StringComparison.OrdinalIgnoreCase) ? false
        : null;

    private static string? Problem(SetupOptions options) =>
        options.FailAt is not null && options.TestInstance is null ? "--fail-after is for a test copy alone (--test-instance)."
        : options.TestInstance is { } name && (name.Length is 0 or > 20 || !name.All(char.IsAsciiLetterOrDigit)) ? "A test copy's name is letters and digits: --test-instance Test."
        : null;
}
