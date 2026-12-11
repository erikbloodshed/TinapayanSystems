using System.Collections.Concurrent;
using TinapayanBMS.ApplicationCore.Interfaces;

namespace TinapayanBMS.Tests.Common.Fixtures;

/// <summary>
/// IViewStateStore kept in memory, in place of the Windows user's file: it starts with what it's given, and keeps what's
/// written for the test to read back. Safe to write from the thread pool. As TinapayanRMS's.
/// </summary>
public sealed class InMemoryViewStateStore(IReadOnlyDictionary<string, IReadOnlyList<string>>? values = null) : IViewStateStore
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _values = new(values ?? new Dictionary<string, IReadOnlyList<string>>());
    private int _writeCount;

    /// <summary>How many writes have been made, the same values or not.</summary>
    public int WriteCount => Volatile.Read(ref _writeCount);

    public IReadOnlyList<string>? ReadList(string key) => _values.GetValueOrDefault(key);

    public void WriteList(string key, IReadOnlyList<string> values)
    {
        _values[key] = [.. values];
        Interlocked.Increment(ref _writeCount);
    }
}
