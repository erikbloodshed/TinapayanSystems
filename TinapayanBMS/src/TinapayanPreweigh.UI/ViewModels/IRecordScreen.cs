using ReactiveUI;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// A screen with a list to open from by name (Plan's saved plans, Mixes, Groups): what the Vim command line's
/// <c>:e name</c> runs. Found by walking up from the keyboard to the first DataContext that is one, as in TinapayanRMS.
/// </summary>
public interface IOpenByName
{
    /// <summary>
    /// Opens the one <paramref name="text"/> names best (<see cref="RecordNameMatch"/>), as picking it in its list does.
    /// False when no name holds it.
    /// </summary>
    bool OpenByName(string text);
}

/// <summary>A screen with something to save, start afresh and delete (Plan, Groups): <c>:w</c>, <c>:new</c>, <c>:delete</c>.</summary>
public interface IRecordScreen
{
    ReactiveCommand<RxVoid, RxVoid> NewCommand { get; }

    ReactiveCommand<RxVoid, RxVoid> SaveCommand { get; }

    ReactiveCommand<RxVoid, RxVoid> DeleteCommand { get; }
}

/// <summary>A screen that prints (Prepare, Plan): <c>:print</c>.</summary>
public interface IPrintScreen
{
    ReactiveCommand<RxVoid, RxVoid> PrintCommand { get; }
}

/// <summary>
/// The record a typed name means: the one named exactly that, else one whose name starts with it, else one whose name
/// holds it, ignoring case; among equals, the first by name. From TinapayanRMS.
/// </summary>
public static class RecordNameMatch
{
    public static T? Best<T>(IEnumerable<T> records, Func<T, string?> nameOf, string text)
        where T : class
    {
        var wanted = text.Trim();
        if (wanted.Length == 0)
        {
            return null;
        }

        T? best = null;
        var bestRank = int.MaxValue;
        var bestName = string.Empty;
        foreach (var record in records)
        {
            var name = nameOf(record) ?? string.Empty;
            var rank = name.Equals(wanted, StringComparison.OrdinalIgnoreCase) ? 0
                : name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) ? 1
                : name.Contains(wanted, StringComparison.OrdinalIgnoreCase) ? 2
                : -1;
            if (rank < 0)
            {
                continue;
            }

            if (rank < bestRank || (rank == bestRank && string.Compare(name, bestName, StringComparison.OrdinalIgnoreCase) < 0))
            {
                best = record;
                bestRank = rank;
                bestName = name;
            }
        }

        return best;
    }
}
