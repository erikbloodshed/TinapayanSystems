using System.Reflection;
using Npgsql;

namespace Tinapayan.Shared.Postgres;

/// <summary>How an app names itself to the server, and what the server ends a transaction with that another got ahead of.</summary>
public static class ServerConnections
{
    /// <summary>
    /// <paramref name="connectionString"/> with the program's name as its Application Name, unless it names one already.
    /// PostgreSQL shows it beside each connection (pg_stat_activity) and puts it in its log with %a in log_line_prefix, so
    /// an app, its server and each test project can be told apart there: the
    /// program is the one whose entry point is running. Every factory names it alike, so they still join each other's runs.
    /// </summary>
    public static string Named(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrEmpty(builder.ApplicationName))
        {
            builder.ApplicationName = Assembly.GetEntryAssembly()?.GetName().Name ?? "Tinapayan";
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// What PostgreSQL ends a transaction with when another beside it got there first, wrapped however EF Core and Npgsql
    /// wrap it: a serialization failure (40001) or a deadlock (40P01). Trying again can only succeed.
    /// </summary>
    public static bool IsCancelledForAnother(Exception exception)
    {
        for (Exception? inner = exception; inner is not null; inner = inner.InnerException)
        {
            if (inner is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
            {
                return true;
            }
        }

        return false;
    }
}
