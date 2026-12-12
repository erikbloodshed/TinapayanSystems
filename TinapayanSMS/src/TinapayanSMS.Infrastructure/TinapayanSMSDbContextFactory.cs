using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tinapayan.Shared.Postgres;

namespace TinapayanSMS.Infrastructure;

/// <summary>
/// Lets `dotnet ef` create a DbContext at design time without running the app. The connection string here is only
/// for migration authoring; the app itself gets its connection string from TinapayanSMS.Maui's appsettings.json.
/// </summary>
public sealed class TinapayanSMSDbContextFactory : IDesignTimeDbContextFactory<TinapayanSMSDbContext>
{
    /// <summary>The dev database. No password: Npgsql reads it from the password file (%APPDATA%\postgresql\pgpass.conf).</summary>
    public const string DevelopmentConnectionString = "Host=localhost;Database=tinapayansms;Username=tinapayansms";

    public TinapayanSMSDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TinapayanSMSDbContext>();
        TinapayanSMSDbContext.Configure(options, DevelopmentConnectionString);
        return new TinapayanSMSDbContext(options.AddInterceptors(new EarlierTablesGuard()).Options);
    }
}
