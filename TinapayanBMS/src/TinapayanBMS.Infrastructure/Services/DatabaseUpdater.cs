using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace TinapayanBMS.Infrastructure.Services;

/// <summary><see cref="IDatabaseUpdater"/> of TinapayanBMS's database (PostgresUpdater), whose updates are its migrations alone.</summary>
/// <param name="moveFrom">The database the data is moved from where there's none yet (InstallationSettings.MoveFromOf).</param>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom = null)
    : PostgresUpdater<TinapayanBMSDbContext>(dbContextFactory, DatabaseBackups.App, backups, moveFrom);
