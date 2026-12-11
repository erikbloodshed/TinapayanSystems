using Microsoft.EntityFrameworkCore.Design;

namespace TinapayanMMS.Infrastructure;

/// <summary>
/// The DbContext <c>dotnet ef</c> makes migrations and the compiled model with, on the developer's database. No password
/// is in it: Npgsql reads the developer's pgpass.conf.
/// </summary>
public sealed class TinapayanMMSDbContextFactory : IDesignTimeDbContextFactory<TinapayanMMSDbContext>
{
    public const string DevelopmentConnectionString = "Host=localhost;Database=tinapayanmms;Username=tinapayanmms";

    public TinapayanMMSDbContext CreateDbContext(string[] args) =>
        new(TinapayanMMSDbContext.CreateOptions(
            Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? DevelopmentConnectionString));
}
