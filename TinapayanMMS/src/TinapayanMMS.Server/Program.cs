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
ServerLog.Starting(log, fingerprint);

// The database is brought up to this build before anything is served: made, or backed up and migrated.
var applied = await app.Services.GetRequiredService<IDatabaseUpdater>().EnsureUpToDateAsync(CancellationToken.None);
if (applied.Count > 0)
{
    var updates = string.Join(", ", applied);
    ServerLog.DatabaseUpdated(log, applied.Count, updates);
}

await app.RunAsync();
