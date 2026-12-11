using Microsoft.EntityFrameworkCore;
using TinapayanBMS.Infrastructure;

namespace TinapayanBMS.Tests.Common.Fixtures;

/// <summary>
/// A context factory on a connection string, as the app's host registers one on its own: for a test's database, a
/// throwaway one, or a connection string a test changed (a password file that isn't there). TinapayanRMS's tests use
/// their SharedTransactionDbContextFactory for this, which TinapayanBMS has no use for.
/// </summary>
public sealed class TestDbContextFactory(string connectionString) : IDbContextFactory<TinapayanBMSDbContext>
{
    public TinapayanBMSDbContext CreateDbContext() => new(TinapayanBMSDbContext.CreateOptions(connectionString));
}
