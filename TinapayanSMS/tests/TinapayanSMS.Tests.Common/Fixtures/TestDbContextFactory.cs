using Microsoft.EntityFrameworkCore;
using TinapayanSMS.Infrastructure;

namespace TinapayanSMS.Tests.Common.Fixtures;

/// <summary>
/// A context factory on a connection string, as the app's host registers one on its own: for a test's database, a
/// throwaway one, or a connection string a test changed (a password file that isn't there). TinapayanRMS's tests use
/// their SharedTransactionDbContextFactory for this, which TinapayanSMS has no use for.
/// </summary>
public sealed class TestDbContextFactory(string connectionString) : IDbContextFactory<TinapayanSMSDbContext>
{
    public TinapayanSMSDbContext CreateDbContext() => new(TinapayanSMSDbContext.CreateOptions(connectionString));
}
