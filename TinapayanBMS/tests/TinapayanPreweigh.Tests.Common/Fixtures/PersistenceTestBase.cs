using Microsoft.EntityFrameworkCore;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Infrastructure;
using TinapayanPreweigh.Infrastructure.Repositories;

namespace TinapayanPreweigh.Tests.Common.Fixtures;

/// <summary>
/// The base of every test class on a database: the database is emptied before each test (Respawn), and contexts, a
/// factory and seeding helpers are made on it. Each concrete class must also carry [Collection(DatabaseCollection.Name)]:
/// xUnit isn't guaranteed to honour it on a base class, and without it tests could run side by side on the one database.
/// </summary>
public abstract class PersistenceTestBase(DatabaseFixtureBase fixture) : IAsyncLifetime
{
    protected static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => new(fixture.ResetAsync());

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    protected TinapayanPreweighDbContext CreateDbContext() => new(TinapayanPreweighDbContext.CreateOptions(fixture.ConnectionString));

    /// <summary>A factory on the test database, as the app's host registers one on its own.</summary>
    protected IDbContextFactory<TinapayanPreweighDbContext> CreateDbContextFactory() => new TestDbContextFactory(fixture.ConnectionString);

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

    private sealed class TestDbContextFactory(string connectionString) : IDbContextFactory<TinapayanPreweighDbContext>
    {
        public TinapayanPreweighDbContext CreateDbContext() => new(TinapayanPreweighDbContext.CreateOptions(connectionString));
    }
}
