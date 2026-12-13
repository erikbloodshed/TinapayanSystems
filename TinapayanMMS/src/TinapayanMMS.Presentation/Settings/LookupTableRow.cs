using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>A row of one of Settings' tables (LookupTableState): the item as stored, and as typed. TinapayanRMS's.</summary>
public abstract class LookupTableRow<TItem> : ObservableRow
    where TItem : class
{
    /// <summary>The item as last read; null for a row typed into the add row.</summary>
    protected internal TItem? Stored { get; private set; }

    public int Id => Stored is { } stored ? IdOf(stored) : 0;

    public bool IsNew => Stored is null;

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
    }

    /// <summary>Nothing typed in it: a new row left blank is no item.</summary>
    public abstract bool IsBlank { get; }

    public bool IsChanged => Stored is { } stored ? DiffersFrom(stored) : !IsBlank;

    public void Load(TItem stored)
    {
        Stored = stored;
        Show(stored);
    }

    /// <summary>The item as typed, with the stored one's id.</summary>
    public abstract TItem ToItem();

    protected abstract int IdOf(TItem item);

    protected abstract void Show(TItem stored);

    protected abstract bool DiffersFrom(TItem stored);
}
