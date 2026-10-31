using Microsoft.EntityFrameworkCore.Design;

namespace TinapayanPreweigh.Infrastructure;

/// <summary>
/// Lets `dotnet ef` create a DbContext at design time without running the WPF host. The connection string here is only
/// for migration authoring; the app itself gets its connection string from TinapayanPreweigh.UI's appsettings.json.
/// </summary>
public sealed class TinapayanPreweighDbContextFactory : IDesignTimeDbContextFactory<TinapayanPreweighDbContext>
{
    /// <summary>The dev database. No password: Npgsql reads it from the password file (%APPDATA%\postgresql\pgpass.conf).</summary>
    public const string DevelopmentConnectionString = "Host=localhost;Database=tinapayanpreweigh;Username=tinapayanpreweigh";

    public TinapayanPreweighDbContext CreateDbContext(string[] args) =>
        new(TinapayanPreweighDbContext.CreateOptions(DevelopmentConnectionString));
}
