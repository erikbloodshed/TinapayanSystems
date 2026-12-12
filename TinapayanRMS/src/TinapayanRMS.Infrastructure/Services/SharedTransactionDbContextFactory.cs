using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Postgres;

namespace TinapayanRMS.Infrastructure.Services;

/// <summary>The app's DbContext factory, and its unit of work (TransactionDbContextFactory).</summary>
/// <param name="clock">The clock each context stamps saved times from (TinapayanRMSDbContext.Clock): the system's by default.</param>
public sealed class SharedTransactionDbContextFactory(string connectionString, TimeProvider? clock = null)
    : TransactionDbContextFactory<TinapayanRMSDbContext>(DatabaseSections.In(connectionString, TinapayanRMSDbContext.Section), Transactions.WritesLockKey)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    protected override DbContextOptions<TinapayanRMSDbContext> OptionsFor(string connectionString) => TinapayanRMSDbContext.CreateOptions(connectionString);

    protected override DbContextOptions<TinapayanRMSDbContext> OptionsFor(DbConnection connection) => TinapayanRMSDbContext.CreateOptions(connection);

    protected override TinapayanRMSDbContext Create(DbContextOptions<TinapayanRMSDbContext> options) => new(options) { Clock = _clock };
}
