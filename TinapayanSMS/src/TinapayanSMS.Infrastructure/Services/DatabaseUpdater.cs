using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace TinapayanSMS.Infrastructure.Services;

/// <summary><see cref="IDatabaseUpdater"/> of TinapayanSMS's database (PostgresUpdater), whose updates are its migrations alone.</summary>
/// <param name="moveFrom">The database the data is moved from where there's none yet (InstallationSettings.MoveFromOf).</param>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom = null)
    : PostgresUpdater<TinapayanSMSDbContext>(dbContextFactory, DatabaseBackups.App, backups, moveFrom);
