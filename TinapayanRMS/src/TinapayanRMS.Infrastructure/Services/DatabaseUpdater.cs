using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace TinapayanRMS.Infrastructure.Services;

/// <summary>
/// <see cref="IDatabaseUpdater"/> of TinapayanRMS's database (PostgresUpdater). The data upgrades run with its migrations, as
/// their seeding (TinapayanRMSDbContext.UseAsyncSeeding), and one added after its migration ran here counts as an update
/// too (DataUpgrades.OverdueAsync).
/// </summary>
/// <param name="moveFrom">The database the data is moved from where there's none yet (InstallationSettings.MoveFromOf).</param>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom = null)
    : PostgresUpdater<TinapayanRMSDbContext>(dbContextFactory, DatabaseBackups.App, backups, moveFrom);
