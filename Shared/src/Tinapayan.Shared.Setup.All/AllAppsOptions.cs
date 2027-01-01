namespace Tinapayan.Shared.Setup.All;

/// <summary>The command line of the setup of all the apps (the repository's docs/adr/0012).</summary>
internal sealed record AllAppsOptions
{
    public bool Yes { get; init; }

    public bool Help { get; init; }

    /// <summary>--apps: the ones to install or update, by name; null without it, for those chosen to begin with.</summary>
    public IReadOnlyList<string>? Apps { get; init; }

    /// <summary>--this-pc or --other-pcs. Data on another PC needs each app's password, which is asked: never with --yes.</summary>
    public DatabasePlace? Place { get; init; }

    public string? PostgresPassword { get; init; }

    public string? TestInstance { get; init; }

    /// <summary>Build-AllSetup's: the folder of the list and the setups to append to this exe, the version, and the setup to write.</summary>
    public Dictionary<string, string> Pack { get; } = new(StringComparer.Ordinal);

    public bool Packing => Pack.Count > 0;

    public static string Usage => """
        TinapayanSystems-Setup.exe                     Install or update the business's applications on this computer, asking each question in turn.
        TinapayanSystems-Setup.exe --yes [--apps <app>,<app>] [--this-pc | --other-pcs]
                                                       The same, without questions: the applications named, or else those to update
                                                       (all of them on a computer with none).
          --this-pc                                    The business's data is on this computer, for it alone.
          --other-pcs                                  It is on this computer, and the business's other computers open it too.
          --postgres-password <password>               Where another person installed PostgreSQL 19 and no setup kept its password.
        Each application's own setup (<app>-Setup.exe) installs it alone, and Settings > Apps changes or uninstalls it.
        Exit codes: 0 done, 3010 done and Windows requires a restart, 1602 cancelled, 1603 failed (that application restored to its previous state).
        The logs are in %ProgramData%\TinapayanSetup\Logs, and each application's in %ProgramData%\<app>\Setup\Logs.
        """;

    private static readonly string[] Valued = ["--apps", "--postgres-password", "--test-instance"];

    private static readonly string[] PackOptions = ["--version", "--setups", "--out"];

    /// <summary>The command line read, and what's wrong with it, if anything.</summary>
    public static AllAppsOptions Parse(IReadOnlyList<string> args, out string? problem)
    {
        var read = new AllAppsOptions();
        for (var i = 0; i < args.Count; i++)
        {
            var given = args[i];
            var flag = given.ToLowerInvariant();
            var packs = PackOptions.Contains(flag, StringComparer.Ordinal);
            string? value = null;
            if (packs || Valued.Contains(flag, StringComparer.Ordinal))
            {
                if (i + 1 == args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    problem = $"{given} takes a value.";
                    return read;
                }

                value = args[++i];
            }

            if (packs)
            {
                read.Pack[flag] = value!;
            }
            else if (With(read, flag, value) is { } with)
            {
                read = with;
            }
            else
            {
                problem = $"\"{given}\" is not something this setup takes.";
                return read;
            }
        }

        problem = Problem(read);
        return read;
    }

    private static AllAppsOptions? With(AllAppsOptions options, string flag, string? value) => flag switch
    {
        "--yes" or "--quiet" or "/quiet" or "/passive" => options with { Yes = true },
        "--help" or "-h" or "/?" or "-?" => options with { Help = true },
        "--this-pc" => options with { Place = DatabasePlace.ThisPc },
        "--other-pcs" => options with { Place = DatabasePlace.ThisPcForOthers },
        "--apps" => options with { Apps = value!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) },
        "--postgres-password" => options with { PostgresPassword = value },
        "--test-instance" => options with { TestInstance = value },
        _ => null,
    };

    private static string? Problem(AllAppsOptions options) =>
        options.Packing && PackOptions.Any(needed => !options.Pack.ContainsKey(needed)) ? $"Packing takes {string.Join(", ", PackOptions)}."
        : options.Apps is { Count: 0 } ? "--apps names none of them: --apps <app>,<app>, or leave it out."
        : options.TestInstance is { } name && (name.Length > 20 || !name.All(char.IsAsciiLetterOrDigit)) ? "A test copy's name is letters and digits: --test-instance Test."
        : options is { TestInstance: not null, Place: DatabasePlace.ThisPcForOthers } ? "A test copy gives no other computer access: give --this-pc."
        : null;
}
