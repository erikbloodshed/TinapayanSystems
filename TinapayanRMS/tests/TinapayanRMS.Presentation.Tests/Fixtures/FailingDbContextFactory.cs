using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Infrastructure;

namespace TinapayanRMS.Presentation.Tests.Fixtures;

/// <summary>
/// The test's own factory, which refuses every context while <see cref="Fail"/> is set, as a database that stops
/// answering does: for a screen's reads and saves to fail part-way through a test, and work again after. While
/// <see cref="Hold"/> is set, a context asked for asynchronously waits for it first, as a slow database keeps a read on its
/// way. It's the unit of work too, as the app's factory is (SharedTransactionDbContextFactory): a snapshot can't be begun
/// either while <see cref="Fail"/> is set.
/// </summary>
/// <param name="inner">The test's own factory, which is the unit of work the runs are passed on to.</param>
public sealed class FailingDbContextFactory(IDbContextFactory<TinapayanRMSDbContext> inner) : IDbContextFactory<TinapayanRMSDbContext>, IUnitOfWork
{
    public const string Message = "Simulated: the database didn't answer in time.";

    private volatile bool _fail;
    private volatile TaskCompletionSource? _hold;

    public bool Fail
    {
        get => _fail;
        set => _fail = value;
    }

    /// <summary>Set to keep every read asked for from then on waiting until it's completed.</summary>
    public TaskCompletionSource? Hold
    {
        get => _hold;
        set => _hold = value;
    }

    public TinapayanRMSDbContext CreateDbContext() => _fail ? throw new TimeoutException(Message) : inner.CreateDbContext();

    public async Task<TinapayanRMSDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        if (_hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken);
        }

        return _fail ? throw new TimeoutException(Message) : await inner.CreateDbContextAsync(cancellationToken);
    }

    public Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken) =>
        _fail ? Task.FromException<T>(new TimeoutException(Message)) : ((IUnitOfWork)inner).RunAsync(work, cancellationToken);

    public Task<T> ReadSnapshotAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken) =>
        _fail ? Task.FromException<T>(new TimeoutException(Message)) : ((IUnitOfWork)inner).ReadSnapshotAsync(work, cancellationToken);
}
