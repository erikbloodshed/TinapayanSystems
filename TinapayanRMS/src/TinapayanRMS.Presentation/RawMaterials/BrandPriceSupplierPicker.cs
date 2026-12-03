using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// The Purchase Cost Setup's Supplier cells on one form: each picks from the suppliers (<see cref="RawMaterialSuppliers"/>),
/// and takes a name typed into it, as the Category picker does (<see cref="CategoryPicker{TCategory}"/>): once the cell is
/// left, the supplier of that name, whatever its case, is picked, and a name that isn't one yet asks whether to add it. A
/// cancelled prompt puts back the supplier the row had. Only one cell has the cursor at a time, so one picker serves them
/// all, for the row whose cell took the cursor last (<see cref="Begin"/>). Each change of a row's supplier is one undo step.
/// </summary>
public sealed class BrandPriceSupplierPicker
{
    private readonly CategoryPicker<Supplier> _picker;

    // The row whose Supplier cell has the cursor, or had it last; kept while its typed name is settled, the prompt included.
    private BrandPriceRow? _row;
    private bool _isCommitting;

    public BrandPriceSupplierPicker(RawMaterialSuppliers suppliers, IUndoRecorder recorder)
    {
        Suppliers = suppliers;
        _picker = new(
            () => suppliers.Find(_row?.SupplierId),
            supplier =>
            {
                if (_row is { } row)
                {
                    recorder.AsUndoStep(() => row.SupplierId = supplier?.Id);
                }
            },
            () => suppliers.Options,
            s => s.Name,
            () => SearchText,
            text => SearchText = text,
            async typed => await suppliers.PromptForNew.Handle(typed),
            suppliers.AddAsync,
            suppliers.RunSafelyAsync,
            suppliers.Added,
            suppliers.ShowFailure);
    }

    /// <summary>The suppliers the cells pick from, and name the rows' suppliers by.</summary>
    public RawMaterialSuppliers Suppliers { get; }

    /// <summary>What's typed into the Supplier cell that has the cursor, settled as it's left (<see cref="CommitAsync"/>).</summary>
    public string SearchText { get; set; } = string.Empty;

    /// <summary><paramref name="row"/>'s Supplier cell took the cursor: its text starts as its supplier's name.</summary>
    public void Begin(BrandPriceRow row)
    {
        if (_isCommitting)
        {
            return;
        }

        _row = row;
        SearchText = Suppliers.NameOf(row.SupplierId) ?? string.Empty;
        _picker.Begin();
    }

    /// <summary>
    /// A supplier picked from <paramref name="row"/>'s list, or none. None is also how the cell answers a name it doesn't
    /// list, on Tab before it says it was left: the row keeps its supplier, and what's typed stays for
    /// <see cref="CommitAsync"/> to settle, so a cancelled prompt leaves nothing to undo. A cell emptied by hand has nothing
    /// typed, and empties the row.
    /// </summary>
    public void Pick(BrandPriceRow row, Supplier? supplier)
    {
        if (supplier is null && SearchText.Trim().Length > 0)
        {
            return;
        }

        row.SupplierId = supplier?.Id;
        SearchText = supplier?.Name ?? string.Empty;
    }

    /// <summary>The cell was left: what's typed is settled, a listed name picked and a new one asked about.</summary>
    public async Task CommitAsync()
    {
        if (_isCommitting)
        {
            return;
        }

        _isCommitting = true;
        try
        {
            await _picker.CommitAsync();
        }
        finally
        {
            _isCommitting = false;
        }
    }
}
