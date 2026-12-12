using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Postgres;

namespace TinapayanMMS.Infrastructure.Services;

/// <summary>The app's DbContext factory, and its unit of work (TransactionDbContextFactory).</summary>
/// <param name="clock">The clock each context stamps saved times from (TinapayanMMSDbContext.Clock): the system's by default.</param>
public sealed class SharedTransactionDbContextFactory(string connectionString, TimeProvider? clock = null)
    : TransactionDbContextFactory<TinapayanMMSDbContext>(DatabaseSections.In(connectionString, TinapayanMMSDbContext.Section), Transactions.WritesLockKey)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    protected override DbContextOptions<TinapayanMMSDbContext> OptionsFor(string connectionString) => TinapayanMMSDbContext.CreateOptions(connectionString);

    protected override DbContextOptions<TinapayanMMSDbContext> OptionsFor(DbConnection connection) => TinapayanMMSDbContext.CreateOptions(connection);

    protected override TinapayanMMSDbContext Create(DbContextOptions<TinapayanMMSDbContext> options) => new(options) { Clock = _clock };
}
