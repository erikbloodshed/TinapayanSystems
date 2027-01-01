using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Testing.Setup;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Setup.Tests.Windows;

/// <summary>TinapayanRMS itself in the database the business's apps share (AppInTheSharedDatabase), as its setup says it is.</summary>
[InheritsTests]
[NotInParallel("SetupDatabase")]
[ClassDataSource<ScratchPostgres>(Shared = SharedType.PerClass)]
public sealed class AppInTheSharedDatabaseTests(ScratchPostgres server) : AppInTheSharedDatabase<TinapayanRMSDbContext>(server, TinapayanRMSApp.Description)
{
    protected override TinapayanRMSDbContext Open(string connectionString) => new(TinapayanRMSDbContext.CreateOptions(connectionString));

    protected override PostgresBackups<TinapayanRMSDbContext> Backups(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory, string folder) =>
        new DatabaseBackups(dbContextFactory, folder);

    protected override IDatabaseUpdater Updater(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom) =>
        new DatabaseUpdater(dbContextFactory, backups, moveFrom);

    protected override void Add(TinapayanRMSDbContext dbContext, string name) => dbContext.RawMaterialCategories.Add(new RawMaterialCategory { Name = name, Type = RawMaterialCategoryType.Ingredient });

    protected override IQueryable<string> Names(TinapayanRMSDbContext dbContext) => dbContext.RawMaterialCategories.Select(record => record.Name);

    protected override async Task AndThenAsync(PostgresBackups<TinapayanRMSDbContext> backups, Func<Task<List<string>>> names)
    {
        await ((DatabaseBackups)backups).StartOverAsync(Cancellation);
        (await names()).Should().BeEmpty("a Master Reset empties the section");
    }
}
