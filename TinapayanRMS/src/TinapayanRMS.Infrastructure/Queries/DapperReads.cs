using System.Data;
using System.Data.Common;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace TinapayanRMS.Infrastructure.Queries;

/// <summary>
/// Reads go through Dapper and writes through EF Core (PLAN.md, "Reads through Dapper, writes through EF
/// Core"). A read borrows a DbContext's connection, so it uses the same connection string as EF, and Dapper
/// opens and closes the connection around the query when EF hasn't already opened it. On a context holding a
/// transaction, a read joins that transaction (<see cref="Command"/>), so a save's untracked reads can come
/// through here too.
/// </summary>
internal static class DapperReads
{
    /// <summary>
    /// Maps a snake_case column (<c>cost_per_base_unit</c>) to its PascalCase property or constructor parameter
    /// (<c>CostPerBaseUnit</c>), and reads a product's stage as EF does (<see cref="ProductStageTypeHandler"/>). Every read
    /// goes through <see cref="Connection"/> or <see cref="Command"/>, so these are set before the first.
    /// </summary>
    static DapperReads()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        SqlMapper.Settings.PreferTypeHandlersForEnums = true;
        SqlMapper.AddTypeHandler(new ProductStageTypeHandler());
    }

    /// <summary>
    /// The ids in <c>@ids</c> (an <see cref="IdList"/>) as a one-column table, for <c>WHERE x IN (…)</c>. Npgsql sends
    /// the array as one parameter however many ids there are, and Dapper leaves it whole for Npgsql rather than
    /// expanding it into a list.
    /// </summary>
    public const string IdsTable = "SELECT unnest(@ids)";

    public static int[] IdList(IEnumerable<int> ids) => [.. ids];

    public static DbConnection Connection(this TinapayanRMSDbContext dbContext) => dbContext.Database.GetDbConnection();

    /// <summary>A command on <paramref name="dbContext"/>'s connection, in its transaction if it has one.</summary>
    public static CommandDefinition Command(
        this TinapayanRMSDbContext dbContext, string sql, object? parameters, CancellationToken cancellationToken) =>
        new(sql, parameters, dbContext.Database.CurrentTransaction?.GetDbTransaction(), cancellationToken: cancellationToken);

    public static async Task<IReadOnlyList<T>> QueryAsync<T>(
        this TinapayanRMSDbContext dbContext, string sql, object? parameters, CancellationToken cancellationToken) =>
        (await dbContext.Connection().QueryAsync<T>(dbContext.Command(sql, parameters, cancellationToken))).AsList();

    public static Task<T?> QuerySingleOrDefaultAsync<T>(
        this TinapayanRMSDbContext dbContext, string sql, object? parameters, CancellationToken cancellationToken) =>
        dbContext.Connection().QuerySingleOrDefaultAsync<T?>(dbContext.Command(sql, parameters, cancellationToken));

    public static async Task<IReadOnlyList<T>> QueryAsync<T>(
        this IDbContextFactory<TinapayanRMSDbContext> dbContextFactory, string sql, object? parameters, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.QueryAsync<T>(sql, parameters, cancellationToken);
    }

    public static async Task<T?> QuerySingleOrDefaultAsync<T>(
        this IDbContextFactory<TinapayanRMSDbContext> dbContextFactory, string sql, object? parameters, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.QuerySingleOrDefaultAsync<T>(sql, parameters, cancellationToken);
    }

    /// <summary>
    /// For a read that needs more than one plain query, such as a multi-mapped join or several queries: as of one moment
    /// (<see cref="AsOfOneMomentAsync"/>), so a save that commits between two of its queries is in neither.
    /// </summary>
    public static async Task<TResult> ReadAsync<TResult>(
        this IDbContextFactory<TinapayanRMSDbContext> dbContextFactory, Func<TinapayanRMSDbContext, Task<TResult>> read, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.AsOfOneMomentAsync(() => read(dbContext), cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="read"/>'s queries on <paramref name="dbContext"/> as of one moment: in the transaction the
    /// context has (a unit of work's, a snapshot's, or a load's reads side by side), or else in one of their own at
    /// Repeatable Read, which reads every query as of the first. At Read Committed, each query read afresh, and a save
    /// committing between two showed a material with units from after it, or a product's add-ins without their section.
    /// </summary>
    public static async Task<T> AsOfOneMomentAsync<T>(this TinapayanRMSDbContext dbContext, Func<Task<T>> read, CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            return await read();
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await read();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
