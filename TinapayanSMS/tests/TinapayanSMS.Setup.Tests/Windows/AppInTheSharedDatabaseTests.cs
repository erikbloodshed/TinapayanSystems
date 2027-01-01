using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Testing.Setup;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Infrastructure;
using TinapayanSMS.Infrastructure.Services;

namespace TinapayanSMS.Setup.Tests.Windows;

/// <summary>TinapayanSMS itself in the database the business's apps share (AppInTheSharedDatabase), as its setup says it is.</summary>
[InheritsTests]
[NotInParallel("SetupDatabase")]
[ClassDataSource<ScratchPostgres>(Shared = SharedType.PerClass)]
public sealed class AppInTheSharedDatabaseTests(ScratchPostgres server) : AppInTheSharedDatabase<TinapayanSMSDbContext>(server, TinapayanSMSApp.Description)
{
    protected override TinapayanSMSDbContext Open(string connectionString) => new(TinapayanSMSDbContext.CreateOptions(connectionString));

    protected override PostgresBackups<TinapayanSMSDbContext> Backups(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory, string folder) =>
        new DatabaseBackups(dbContextFactory, folder);

    protected override IDatabaseUpdater Updater(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom) =>
        new DatabaseUpdater(dbContextFactory, backups, moveFrom);

    protected override void Add(TinapayanSMSDbContext dbContext, string name) => dbContext.ProductCategories.Add(new ProductCategory { Name = name });

    protected override IQueryable<string> Names(TinapayanSMSDbContext dbContext) => dbContext.ProductCategories.Select(record => record.Name);
}
