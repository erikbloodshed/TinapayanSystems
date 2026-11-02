using Microsoft.EntityFrameworkCore.Design;

namespace TinapayanBMS.Infrastructure;

/// <summary>
/// Lets `dotnet ef` create a DbContext at design time without running the WPF host. The connection string here is only
/// for migration authoring; the app itself gets its connection string from TinapayanBMS.UI's appsettings.json.
/// </summary>
public sealed class TinapayanBMSDbContextFactory : IDesignTimeDbContextFactory<TinapayanBMSDbContext>
{
    /// <summary>The dev database. No password: Npgsql reads it from the password file (%APPDATA%\postgresql\pgpass.conf).</summary>
    public const string DevelopmentConnectionString = "Host=localhost;Database=tinapayanbms;Username=tinapayanbms";

    public TinapayanBMSDbContext CreateDbContext(string[] args) =>
        new(TinapayanBMSDbContext.CreateOptions(DevelopmentConnectionString));
}
