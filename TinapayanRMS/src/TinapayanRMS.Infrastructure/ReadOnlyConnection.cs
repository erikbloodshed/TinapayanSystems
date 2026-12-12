using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Tinapayan.Shared.Postgres;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// Makes a server's database connection read-only: every transaction on it starts read-only
/// (default_transaction_read_only), so PostgreSQL refuses an INSERT, UPDATE or DELETE whatever code runs it. The MCP
/// server and the Recipe API read the database the app saves to, and only read, but this doesn't rest on that. Both build
/// their hosts from DatabaseHost, so it sits beside it. With <see cref="UserKey"/> set, as the installed Recipe API has it,
/// the connection is also made as a role that can only read (scripts/New-DatabaseReader.ps1), which no code on the
/// connection can turn the read-only transactions off for.
/// </summary>
public static class ReadOnlyConnection
{
    /// <summary>
    /// The setting naming the PostgreSQL role to connect as, such as tinapayanrms_reader, whose password is in the Windows
    /// user's pgpass.conf as the app's own role's is. Unset, the app's own role, in read-only transactions all the same.
    /// </summary>
    public const string UserKey = "Database:ReadOnlyUser";

    /// <summary>
    /// The setting naming the password file to sign in with, in pgpass.conf's form, in place of the Windows user's own:
    /// the Recipe API's service has no user profile, so it sets its own (RecipeApiService). Unset, the user's pgpass.conf.
    /// </summary>
    public const string PasswordFileKey = "Database:PasswordFile";

    /// <summary>
    /// How many seconds a connection left idle in its pool stays open. A restore can't end the connections of another role,
    /// such as the reader's, and waits 30 seconds for them to go (DatabaseBackups), where a pool's default of 5 minutes
    /// would refuse the restore for up to 5 minutes after the Recipe API's last request.
    /// </summary>
    public const int IdleLifetimeSeconds = 10;

    /// <summary>How often, in seconds, the pool looks for connections left idle: at most <see cref="IdleLifetimeSeconds"/>.</summary>
    public const int PruningIntervalSeconds = 5;

    /// <summary>
    /// <paramref name="connectionString"/>, its transactions read-only, as <paramref name="user"/> when one is given, with
    /// the password from <paramref name="passwordFile"/> when one is given. Until an app opens a database from before it had
    /// a section, its tables are read where they were (DatabaseSections.OrEarlier).
    /// </summary>
    public static string Of(string connectionString, string? user = null, string? passwordFile = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(DatabaseSections.OrEarlier(connectionString, TinapayanRMSDbContext.Section))
        {
            Options = "-c default_transaction_read_only=on",
            ConnectionIdleLifetime = IdleLifetimeSeconds,
            ConnectionPruningInterval = PruningIntervalSeconds,
        };
        if (!string.IsNullOrWhiteSpace(user))
        {
            builder.Username = user.Trim();
        }

        if (!string.IsNullOrWhiteSpace(passwordFile))
        {
            builder.Passfile = passwordFile.Trim();
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// Puts a read-only copy of the app's connection string (appsettings.json's, which DatabaseHost added) over it, as the
    /// role <see cref="UserKey"/> names when it's set, with the password file <see cref="PasswordFileKey"/> names when it's set.
    /// </summary>
    public static void Apply(HostBuilderContext context, IConfigurationBuilder config)
    {
        var settings = config.Build();
        var connectionString = settings.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");
        config.AddInMemoryCollection([new("ConnectionStrings:Default", Of(connectionString, settings[UserKey], settings[PasswordFileKey]))]);
    }
}
