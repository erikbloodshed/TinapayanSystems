using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace TinapayanBMS.Infrastructure.Services;

/// <summary><see cref="IDatabaseUpdater"/> of TinapayanBMS's database (PostgresUpdater), whose updates are its migrations alone.</summary>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory, IDatabaseBackups backups)
    : PostgresUpdater<TinapayanBMSDbContext>(dbContextFactory, DatabaseBackups.App, backups);
