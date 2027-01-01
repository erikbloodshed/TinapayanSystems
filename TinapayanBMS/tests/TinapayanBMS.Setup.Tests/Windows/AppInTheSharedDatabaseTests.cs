using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Testing.Setup;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure;
using TinapayanBMS.Infrastructure.Services;

namespace TinapayanBMS.Setup.Tests.Windows;

/// <summary>TinapayanBMS itself in the database the business's apps share (AppInTheSharedDatabase), as its setup says it is.</summary>
[InheritsTests]
[NotInParallel("SetupDatabase")]
[ClassDataSource<ScratchPostgres>(Shared = SharedType.PerClass)]
public sealed class AppInTheSharedDatabaseTests(ScratchPostgres server) : AppInTheSharedDatabase<TinapayanBMSDbContext>(server, TinapayanBMSApp.Description)
{
    protected override TinapayanBMSDbContext Open(string connectionString) => new(TinapayanBMSDbContext.CreateOptions(connectionString));

    protected override PostgresBackups<TinapayanBMSDbContext> Backups(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory, string folder) =>
        new DatabaseBackups(dbContextFactory, folder);

    protected override IDatabaseUpdater Updater(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom) =>
        new DatabaseUpdater(dbContextFactory, backups, moveFrom);

    protected override void Add(TinapayanBMSDbContext dbContext, string name) => dbContext.Staff.Add(new StaffMember { Name = name, Roles = StaffRoles.ProductionPlanner });

    protected override IQueryable<string> Names(TinapayanBMSDbContext dbContext) => dbContext.Staff.Select(record => record.Name);
}
