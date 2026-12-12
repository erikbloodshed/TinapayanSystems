using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Server;
using TinapayanMMS.Server.Certificates;

// --fingerprint prints the certificate's fingerprint (making the certificate first if there's none) and stops: what
// Setup-Server.ps1 prints for each PC to pin (docs/adr/0003).
var app = ServerHost.Build(args);
var fingerprint = ServerCertificate.FingerprintOf(ServerCertificate.LoadOrCreate(ServerHost.DataFolder(app.Configuration)));
if (args.Contains("--fingerprint"))
{
    Console.WriteLine(fingerprint);
    return;
}

// --reset-password <user> gives a user a new password, read from the first line of standard input, and ends their
// sign-ins: Reset-Password.ps1, for a forgotten one, on the PC that holds the database.
if (Array.IndexOf(args, "--reset-password") is var reset and >= 0)
{
    var userName = args.ElementAtOrDefault(reset + 1) ?? throw new BusinessRuleException("Name the user: --reset-password <user name>.");
    var users = app.Services.GetRequiredService<IUserRepository>();
    var user = await users.FindByUserNameAsync(userName, CancellationToken.None)
        ?? throw new BusinessRuleException($"There's no user named {userName}.");
    (user.PasswordHash, user.PasswordSalt, user.PasswordIterations) = PasswordRules.Hash(Console.ReadLine() ?? string.Empty);
    user.PasswordChangedAt = DateTime.Now;
    user.IsActive = true;
    await users.SaveAsync(user, CancellationToken.None);
    await app.Services.GetRequiredService<ISessionRepository>().EndAllOfAsync(user.Id, DateTime.Now, CancellationToken.None);
    Console.WriteLine($"{user.UserName}'s password is reset, and their sign-ins ended.");
    return;
}

var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("TinapayanMMS.Server");

// --update-database brings the database up to this build, says what it did, and stops: setup runs it before it starts
// the service (docs/adr/0031), as Windows waits only about 30 seconds for a service to start, and a backup and the
// updates can take longer. A database a newer server has updated stops it with exit code 1.
if (args.Contains("--update-database"))
{
    try
    {
        var update = await app.Services.GetRequiredService<IDatabaseUpdater>().EnsureUpToDateAsync(CancellationToken.None);
        if (update.BackupPath is { } backup)
        {
            Console.WriteLine($"Backed the database up to {backup}");
        }

        foreach (var applied in update.Applied)
        {
            Console.WriteLine($"Applied {applied}");
        }

        Console.WriteLine(update.Applied.Count == 0 ? "The database is up to date." : $"The database is up to date: {update.Applied.Count} updates applied.");
        if (update.Applied.Count > 0)
        {
            var updates = string.Join(", ", update.Applied);
            ServerLog.DatabaseUpdated(log, update.Applied.Count, updates);
        }
    }
    catch (BusinessRuleException refused)
    {
        await Console.Error.WriteLineAsync(refused.Message);
        Environment.ExitCode = 1;
    }

    return;
}

ServerLog.Starting(log, fingerprint);

// The database is brought up to this build before anything is served: made, or backed up and migrated. After setup's
// --update-database there's nothing left to do here.
var startUpdate = await app.Services.GetRequiredService<IDatabaseUpdater>().EnsureUpToDateAsync(CancellationToken.None);
if (startUpdate.Applied.Count > 0)
{
    var updates = string.Join(", ", startUpdate.Applied);
    ServerLog.DatabaseUpdated(log, startUpdate.Applied.Count, updates);
}

await ServerHost.RunAsync(app);
