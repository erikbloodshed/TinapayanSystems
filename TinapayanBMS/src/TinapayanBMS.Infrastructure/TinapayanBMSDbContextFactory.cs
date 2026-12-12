using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tinapayan.Shared.Postgres;

namespace TinapayanBMS.Infrastructure;

/// <summary>
/// Lets `dotnet ef` create a DbContext at design time without running the app. The connection string here is only
/// for migration authoring; the app itself gets its connection string from TinapayanBMS.Maui's appsettings.json.
/// </summary>
public sealed class TinapayanBMSDbContextFactory : IDesignTimeDbContextFactory<TinapayanBMSDbContext>
{
    /// <summary>The dev database. No password: Npgsql reads it from the password file (%APPDATA%\postgresql\pgpass.conf).</summary>
    public const string DevelopmentConnectionString = "Host=localhost;Database=tinapayanbms;Username=tinapayanbms";

    public TinapayanBMSDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TinapayanBMSDbContext>();
        TinapayanBMSDbContext.Configure(options, DevelopmentConnectionString);
        return new TinapayanBMSDbContext(options.AddInterceptors(new EarlierTablesGuard()).Options);
    }
}
