using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Server;
using TinapayanMMS.Server.Certificates;

// The database is made ready as the server starts (DatabaseBeforeServing); the commands below never start it.
var app = ServerHost.Build(args, builder => builder.Services.AddHostedService<DatabaseBeforeServing>());

// --fingerprint prints the certificate's fingerprint (making the certificate first if there's none) and stops: what
// Setup-Server.ps1 prints for each PC to pin (docs/adr/0003).
var fingerprint = ServerCertificate.FingerprintOf(ServerCertificate.LoadOrCreate(ServerHost.DataFolder(app.Configuration)));
if (args.Contains(ServerCommands.Fingerprint))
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
    (user.PasswordHash, user.PasswordSalt, user.PasswordIterations) = AccountPasswordRules.Hash(Console.ReadLine() ?? string.Empty);
    user.PasswordChangedAt = DateTime.Now;
    user.IsActive = true;
    await users.SaveAsync(user, CancellationToken.None);
    await app.Services.GetRequiredService<ISessionRepository>().EndAllOfAsync(user.Id, DateTime.Now, CancellationToken.None);
    Console.WriteLine($"{user.UserName}'s password is reset, and their sign-ins ended.");
    return;
}

// --update-database brings the database up to this build, says what it did, and stops (DatabaseUpdateRun).
if (DatabaseUpdateCommand.IsAsked(args))
{
    Environment.ExitCode = await DatabaseUpdateRun.CommandAsync(app);
    return;
}

var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("TinapayanMMS.Server");
ServerLog.Starting(log, fingerprint);
await ServerHost.RunAsync(app);
