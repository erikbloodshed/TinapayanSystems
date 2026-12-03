using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;

namespace TinapayanRMS.Components.Shared;

/// <summary>
/// The handlers of a table's cells (a <see cref="LineGrid{TRow}"/>'s fields), each made once for its row and cell and kept
/// with the row, as LineGrid's and FolderTree's RowEvents are. A lambda over the row in the markup is a new callback on
/// every drawing, so every cell of every row took new parameters, and was drawn again, each time anything on the screen
/// changed. Blazor takes a callback with the same receiver and delegate as unchanged (its ChangeDetection counts an
/// EventCallback immutable), so a cell given the one it had is left alone when the table is drawn for something else.
/// </summary>
/// <param name="receiver">The component whose markup the cells are in, drawn again after a handler runs, as it was for its lambdas.</param>
public sealed class RowHandlers(IHandleEvent receiver)
{
    // Keyed by the row, weakly: a row that's gone takes its handlers with it, and nothing here keeps it.
    private readonly ConditionalWeakTable<object, Dictionary<string, object>> _made = [];

    /// <summary>
    /// The callback that runs <paramref name="handle"/> on <paramref name="row"/> for its <paramref name="cell"/>, made the
    /// first time it's asked for. <paramref name="handle"/> is a static lambda over the row it's given (no closure, so
    /// nothing is made on a drawing); <paramref name="cell"/> names the cell, the property it sets.
    /// </summary>
    public EventCallback<T> Of<TRow, T>(TRow row, string cell, Action<TRow, T> handle)
        where TRow : class
    {
        var made = _made.GetOrCreateValue(row);
        if (!made.TryGetValue(cell, out var callback))
        {
            callback = EventCallback.Factory.Create<T>(receiver, value => handle(row, value));
            made[cell] = callback;
        }

        return (EventCallback<T>)callback;
    }

    /// <summary>
    /// The callback that runs <paramref name="handle"/> on <paramref name="row"/> for its <paramref name="cell"/>'s event that
    /// carries nothing (the cell took the cursor), made the first time it's asked for, as <see cref="Of{TRow,T}"/>.
    /// </summary>
    public EventCallback Of<TRow>(TRow row, string cell, Action<TRow> handle)
        where TRow : class
    {
        var made = _made.GetOrCreateValue(row);
        if (!made.TryGetValue(cell, out var callback))
        {
            callback = EventCallback.Factory.Create(receiver, () => handle(row));
            made[cell] = callback;
        }

        return (EventCallback)callback;
    }

    /// <summary>The same, for a handler with work to await (the cell was left, and what was typed is settled).</summary>
    public EventCallback Of<TRow>(TRow row, string cell, Func<TRow, Task> handle)
        where TRow : class
    {
        var made = _made.GetOrCreateValue(row);
        if (!made.TryGetValue(cell, out var callback))
        {
            callback = EventCallback.Factory.Create(receiver, () => handle(row));
            made[cell] = callback;
        }

        return (EventCallback)callback;
    }
}