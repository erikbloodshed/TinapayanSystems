using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace TinapayanMMS.Infrastructure.Services;

/// <summary>
/// <see cref="IDatabaseUpdater"/> of TinapayanMMS's database (PostgresUpdater). Setup runs it before it starts the service
/// (--update-database, docs/adr/0031), and MMS Server runs it again as it starts, finding nothing left to do.
/// </summary>
/// <param name="moveFrom">The database MMS had to itself, which the data is moved from where there's none yet (Database:MoveFrom).</param>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom = null)
    : PostgresUpdater<TinapayanMMSDbContext>(dbContextFactory, DatabaseBackups.App, backups, moveFrom);
