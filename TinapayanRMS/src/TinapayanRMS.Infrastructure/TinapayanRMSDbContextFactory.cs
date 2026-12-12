using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tinapayan.Shared.Postgres;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// Lets `dotnet ef` create a DbContext at design time without running the app.
/// The connection string here is only for migration authoring; the app itself
/// gets its connection string from TinapayanRMS.Maui's appsettings.json.
/// </summary>
public sealed class TinapayanRMSDbContextFactory : IDesignTimeDbContextFactory<TinapayanRMSDbContext>
{
    /// <summary>The dev database. No password: Npgsql reads it from the password file (%APPDATA%\postgresql\pgpass.conf).</summary>
    public const string DevelopmentConnectionString = "Host=localhost;Database=tinapayanrms;Username=tinapayanrms";

    public TinapayanRMSDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TinapayanRMSDbContext>();
        TinapayanRMSDbContext.Configure(options, DevelopmentConnectionString);
        return new TinapayanRMSDbContext(options.AddInterceptors(new EarlierTablesGuard()).Options);
    }
}
