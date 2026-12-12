using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tinapayan.Shared.Postgres;

namespace TinapayanMMS.Infrastructure;

/// <summary>
/// The DbContext <c>dotnet ef</c> makes migrations and the compiled model with, on the developer's database. No password
/// is in it: Npgsql reads the developer's pgpass.conf.
/// </summary>
public sealed class TinapayanMMSDbContextFactory : IDesignTimeDbContextFactory<TinapayanMMSDbContext>
{
    public const string DevelopmentConnectionString = "Host=localhost;Database=tinapayanmms;Username=tinapayanmms";

    public TinapayanMMSDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TinapayanMMSDbContext>();
        TinapayanMMSDbContext.Configure(options, Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? DevelopmentConnectionString);
        return new TinapayanMMSDbContext(options.AddInterceptors(new EarlierTablesGuard()).Options);
    }
}
