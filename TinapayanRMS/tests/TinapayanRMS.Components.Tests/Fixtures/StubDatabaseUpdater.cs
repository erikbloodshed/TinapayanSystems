using System.Data.Common;
using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.Components.Tests.Fixtures;

/// <summary>
/// The database made ready, for the component tests, which have no database: up to date at once, or, with
/// <see cref="Updates"/> set, applying that many until <see cref="Release"/> lets it finish; or, with
/// <see cref="Unreachable"/> set, out of reach, as a server that won't let the app in is.
/// </summary>
public sealed class StubDatabaseUpdater : IDatabaseUpdater
{
    public int Updates { get; init; }

    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool Unreachable { get; set; }

    public async Task<DatabaseUpdate> UpdateAsync(Action<int>? applying, CancellationToken cancellationToken)
    {
        if (Unreachable)
        {
            throw new OutOfReach();
        }

        if (Updates == 0)
        {
            return new DatabaseUpdate(0, null, Created: false);
        }

        applying?.Invoke(Updates);
        await Release.Task;
        return new DatabaseUpdate(Updates, null, Created: false);
    }

    /// <summary>What a driver throws for a server it couldn't sign in to: no SQLSTATE, as Npgsql's "No password has been provided".</summary>
    private sealed class OutOfReach() : DbException("No password has been provided but the backend requires one");
}