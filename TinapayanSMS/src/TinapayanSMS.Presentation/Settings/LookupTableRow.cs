using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanSMS.Presentation.Settings;

/// <summary>
/// A row of one of Settings' tables, typed straight into: a stored item (<see cref="Id"/> above 0) or one not saved yet.
/// It keeps the item as last read (<see cref="Load"/>), so it can tell whether it was changed since. Each table's row
/// says what it shows beyond the name, and how it tells a change and makes the item Save writes. As TinapayanRMS's.
/// </summary>
/// <typeparam name="TItem">The kind of item the table holds.</typeparam>
public abstract class LookupTableRow<TItem> : ObservableRow
    where TItem : class
{
    /// <summary>The item as last read; null for a row not saved yet.</summary>
    protected internal TItem? Stored { get; private set; }

    /// <summary>The stored item's id; 0 for a row not saved yet.</summary>
    public int Id => Stored is { } stored ? IdOf(stored) : 0;

    /// <summary>Whether the row isn't saved yet.</summary>
    public bool IsNew => Stored is null;

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
    }

    /// <summary>Whether nothing is typed in it: a new row like that is left out of a Save.</summary>
    public abstract bool IsBlank { get; }

    /// <summary>
    /// Whether Save has something to write for it: a new row with anything typed in it, or a stored one that differs from
    /// the item as last read.
    /// </summary>
    public bool IsChanged => Stored is { } stored ? DiffersFrom(stored) : !IsBlank;

    /// <summary>Shows <paramref name="stored"/>, as stored, and takes it as what a change is told from.</summary>
    public void Load(TItem stored)
    {
        Stored = stored;
        Show(stored);
    }

    /// <summary>The item as the row has it, for Save to check and write: under its id, 0 for a new one.</summary>
    public abstract TItem ToItem();

    /// <summary>The item's id.</summary>
    protected abstract int IdOf(TItem item);

    /// <summary>Puts <paramref name="stored"/>'s name and the rest into the row.</summary>
    protected abstract void Show(TItem stored);

    /// <summary>Whether the row differs from <paramref name="stored"/> (a name differing only in the spaces around it doesn't).</summary>
    protected abstract bool DiffersFrom(TItem stored);
}
