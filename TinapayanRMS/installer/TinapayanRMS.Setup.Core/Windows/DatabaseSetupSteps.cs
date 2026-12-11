using System.Text;
using TinapayanRMS.Setup.Core.Transactions;

namespace TinapayanRMS.Setup.Core.Windows;

/// <summary>
/// The postgres password kept on the PC for its administrators alone (docs/adr/0023): its own pgpass.conf in
/// %ProgramData%\TinapayanRMS\Postgres, and PostgresPasswordKept in HKLM, so no setup on the PC asks for it again.
/// </summary>
public static class KeptPassword
{
    public static string Folder => Path.GetDirectoryName(MachineReader.KeptPasswordFile)!;

    public static void Write(string password)
    {
        Folders.Protect(Folder);
        File.WriteAllText(MachineReader.KeptPasswordFile, PostgresInstallRules.KeptLine(password) + "\r\n", new UTF8Encoding(false));
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var key = machine.CreateSubKey(InstallIdentity.Shop.RegistryKey, writable: true);
        key.SetValue(PostgresInstallRules.KeptValue, 1, Microsoft.Win32.RegistryValueKind.DWord);
    }
}

/// <summary>A postgres password typed (PostgreSQL installed by someone else) kept before PostgreSQL is set up with it.</summary>
public sealed class KeepPostgresPasswordStep(string password, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.UndoneBy(
        new RestoreRegistryKeyUndo(RegistryRoot.LocalMachine, InstallIdentity.Shop.RegistryKey, RegistryPlaces.Key(RegistryRoot.LocalMachine, InstallIdentity.Shop.RegistryKey)),
        FolderSnapshot.Take(context, KeptPassword.Folder)));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        KeptPassword.Write(password);
        return Task.CompletedTask;
    }
}

/// <summary>The app's role, tinapayanrms, and the Windows user's pgpass.conf holding its password, as the app reads them.</summary>
public static class AppRole
{
    /// <summary>The role the app reaches PostgreSQL as, on every PC: Setup-Database.ps1's, and appsettings.json's.</summary>
    public const string Name = "tinapayanrms";

    /// <summary>
    /// The pgpass.conf of the Windows user setup sets PostgreSQL up for, the one signed in at the PC (<see cref="SignedInUser"/>),
    /// which the app, psql and pg_dump read as them.
    /// </summary>
    public static string UserPassFile => SignedInUser.PassFile;

    /// <summary>Whether the file holds a password for the role on this PC's PostgreSQL (5432).</summary>
    public static bool IsKnownIn(string passFile) =>
        File.Exists(passFile) && PgPassRules.PasswordOf(File.ReadAllLines(passFile), "localhost", PostgresPortRules.Default, "postgres", Name) is not null;

    /// <summary>
    /// The role's line put first in the file, in place of any for it on this PC's port, the others kept as they are after
    /// it: libpq takes the first line that matches, so an older one for any host, port or role (*:*:*:tinapayanrms:old)
    /// never wins over the password just set.
    /// </summary>
    public static void WriteLine(string passFile, string password)
    {
        var port = PostgresPortRules.Default.ToString(System.Globalization.CultureInfo.InvariantCulture);
        List<string> kept = [PgPassRules.Line("localhost", port, "*", Name, password)];
        if (File.Exists(passFile))
        {
            kept.AddRange(File.ReadAllLines(passFile).Where(line => !line.StartsWith($"localhost:{port}:*:{Name}:", StringComparison.Ordinal)));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(passFile)!);
        File.WriteAllText(passFile, string.Join("\r\n", kept) + "\r\n", new UTF8Encoding(false));
    }
}

/// <summary>
/// PostgreSQL set up for the app, as the Windows user installing (docs/adr/0023), as Setup-Database.ps1 does it by hand:
/// the tinapayanrms role made as postgres (LOGIN, CREATEDB: a restore and a backup's weekly proof make databases of their
/// own) with a new password, put in the user's own pgpass.conf. A role there already, made for another Windows user,
/// keeps the password every other user's file holds: setup leaves it, and the update, to the app as it opens. Undone by
/// dropping the role it made and putting the user's pgpass.conf back.
/// </summary>
public sealed class SetUpDatabaseStep(PostgresTarget superuser, string userPassFile, string title) : ITransactionStep
{
    private bool roleExisted;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        roleExisted = await Psql.RunAsync(context, superuser, $"SELECT count(*) FROM pg_roles WHERE rolname = '{AppRole.Name}'", ct).ConfigureAwait(false) == "1";
        return StepChanges.UndoneBy(
            new DeleteEmptyFolderUndo(Path.GetDirectoryName(userPassFile)!),
            FileBefore.Capture(context, userPassFile),
            new RestoreRoleUndo(superuser, AppRole.Name, roleExisted, VerifierCopy: null));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (!roleExisted)
        {
            var password = PasswordGenerator.New();
            await Psql.RunSecretAsync(context, superuser, $"CREATE ROLE \"{AppRole.Name}\" LOGIN CREATEDB PASSWORD '{password}';", ct).ConfigureAwait(false);
            context.Faults.At("role made");
            AppRole.WriteLine(userPassFile, password);
            context.Faults.At("password kept");
        }
        else if (!AppRole.IsKnownIn(userPassFile))
        {
            detail?.Report($"{AppRole.Name} is there already, with another Windows user's password: the app asks for it as it opens");
            return;
        }

        // Signed in as the role with the user's own file, as the app will.
        await Psql.RunAsync(context, superuser with { Role = AppRole.Name, PassFile = userPassFile }, "SELECT 1", ct).ConfigureAwait(false);
    }
}

/// <summary>A role setup made, dropped again; one whose password setup reset, given its old one back (kept in the rollback folder).</summary>
public sealed record RestoreRoleUndo(PostgresTarget Superuser, string Role, bool Existed, string? VerifierCopy) : UndoAction
{
    public override string Describe() => Existed ? $"Gave the role {Role} back its password" : $"Dropped the role {Role}";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (!Existed)
        {
            await Psql.RunAsync(context, Superuser, $"DROP ROLE IF EXISTS \"{Psql.Name(Role)}\"", ct).ConfigureAwait(false);
        }
        else if (VerifierCopy is not null && File.Exists(VerifierCopy) && (await File.ReadAllTextAsync(VerifierCopy, ct).ConfigureAwait(false)).Trim() is { Length: > 0 } verifier
                 && !verifier.Contains('\'', StringComparison.Ordinal))
        {
            await Psql.RunSecretAsync(context, Superuser, $"ALTER ROLE \"{Psql.Name(Role)}\" PASSWORD '{verifier}';", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// A step on the database as the app's role, run only where the Windows user installing has the role's password: one
/// whose role another Windows user's setup made leaves the database to the app as it opens for them (docs/adr/0023),
/// and says so. Asked as it's captured, after an earlier step may have put the password in the user's file.
/// </summary>
public sealed class AsAppRoleStep(ITransactionStep step, string userPassFile) : ITransactionStep
{
    private bool skipped;

    public string Title => step.Title;

    /// <summary>The step it runs as the app's role.</summary>
    public ITransactionStep Step => step;

    /// <summary>Whether it was left to the app, the user installing having no password for the role.</summary>
    public bool Skipped => skipped;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        skipped = !AppRole.IsKnownIn(userPassFile);
        return skipped ? Task.FromResult(StepChanges.None) : step.CaptureAsync(context, ct);
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (skipped)
        {
            detail?.Report($"left to the app as it opens: this Windows user has no password for {AppRole.Name}");
            return Task.CompletedTask;
        }

        return step.RunAsync(context, detail, ct);
    }
}

/// <summary>
/// The shop's database brought up to the new version by the new app (TinapayanRMS.Maui.exe --update-database,
/// docs/adr/0023), before the Recipe API starts: a restore cut short put back, a Before update backup, then the updates,
/// each said as it's done; a database that isn't there made. It runs as the Windows user installing, with the role's
/// password from their own pgpass.conf, on the database the install names (ConnectionStrings__Default, over the staged
/// app's own, which has no installation.ini yet). Where the backups folder is another Windows user's, the app leaves the
/// update to itself as it opens for them. Undone by the database's copy.
/// </summary>
public sealed class UpdateDatabaseStep(string staged, string database, string userPassFile, string title) : ITransactionStep
{
    /// <summary>The app's exit codes for --update-database (DatabaseUpdateCommand).</summary>
    public const int Done = 0, Refused = 1, LeftToTheApp = 3;

    public string Title => title;

    /// <summary>Whether the app left the update to itself as it next opens (the backups folder another Windows user's).</summary>
    public bool LeftToApp { get; private set; }

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var update = await context.Windows.Programs.RunAsync(Path.Combine(staged, "TinapayanRMS.Maui.exe"), ["--update-database"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__Default"] = $"Host=localhost;Database={Psql.Name(database)};Username={AppRole.Name}",
                ["PGPASSFILE"] = userPassFile,
            }, detail, ct).ConfigureAwait(false);
        switch (update.ExitCode)
        {
            case Done:
                return;
            case LeftToTheApp:
                LeftToApp = true;
                return;
            case Refused:
                throw new InvalidOperationException($"The new version won't update {database}: {update.Said}");
            default:
                throw new InvalidOperationException(update.Said.Length > 0 ? update.Said : $"The app's update ended with {update.ExitCode}.");
        }
    }
}
