using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace TinapayanSMS.Infrastructure.Services;

/// <summary><see cref="IDatabaseUpdater"/> of TinapayanSMS's database (PostgresUpdater), whose updates are its migrations alone.</summary>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory, IDatabaseBackups backups)
    : PostgresUpdater<TinapayanSMSDbContext>(dbContextFactory, DatabaseBackups.App, backups);
