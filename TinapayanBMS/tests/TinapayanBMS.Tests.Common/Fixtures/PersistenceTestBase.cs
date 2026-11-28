using Microsoft.EntityFrameworkCore;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure;
using TinapayanBMS.Infrastructure.Repositories;

namespace TinapayanBMS.Tests.Common.Fixtures;

/// <summary>
/// The base of every test class on a database: the database is emptied before each test (Respawn), and contexts, a
/// factory and seeding helpers are made on it.
/// <para>
/// Each concrete class names its collection itself, as TinapayanRMS's do: [NotInParallel(DatabaseCollection.Name)] and
/// [ClassDataSource&lt;DatabaseFixture&gt;(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]. Without NotInParallel
/// the class's tests would run side by side against one database, each resetting it under the others; without the keyed
/// ClassDataSource, TUnit has no fixture to construct it with.
/// </para>
/// </summary>
public abstract class PersistenceTestBase(DatabaseFixtureBase fixture)
{
    protected static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    /// <summary>Empties the test database before each test.</summary>
    [Before(Test)]
    public Task ResetDatabaseAsync() => fixture.ResetAsync();

    protected TinapayanBMSDbContext CreateDbContext() => new(TinapayanBMSDbContext.CreateOptions(fixture.ConnectionString));

    /// <summary>A factory on the test database, as the app's host registers one on its own.</summary>
    protected IDbContextFactory<TinapayanBMSDbContext> CreateDbContextFactory() => new TestDbContextFactory(fixture.ConnectionString);

    /// <summary>
    /// Copies <paramref name="rms"/>'s recipes into the test database as the app's sync does (RmsSync), so a screen reads
    /// them from the copy, as it does in the app.
    /// </summary>
    protected async Task<RecipeSync> SyncAsync(FakeRmsRecipeSource rms, DateTime? at = null) =>
        await new RmsSync(rms, new RecipeCopyRepository(CreateDbContextFactory()), new TestClock(at ?? new DateTime(2026, 10, 31, 7, 0, 0)))
            .SyncAsync(Cancellation);

    /// <summary>A component group, saved straight to the database.</summary>
    protected async Task<ComponentGroup> AddGroupAsync(string name, int sortOrder, int? useByHours = null)
    {
        await using var dbContext = CreateDbContext();
        var group = new ComponentGroup { Name = name, SortOrder = sortOrder, UseByHours = useByHours };
        dbContext.ComponentGroups.Add(group);
        await dbContext.SaveChangesAsync(Cancellation);
        return group;
    }

    private sealed class TestDbContextFactory(string connectionString) : IDbContextFactory<TinapayanBMSDbContext>
    {
        public TinapayanBMSDbContext CreateDbContext() => new(TinapayanBMSDbContext.CreateOptions(connectionString));
    }
}
