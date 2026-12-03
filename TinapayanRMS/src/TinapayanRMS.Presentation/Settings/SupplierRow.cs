using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>A row of Settings' Suppliers table: a supplier's name.</summary>
public sealed class SupplierRow : LookupTableRow<Supplier>
{
    public override bool IsBlank => string.IsNullOrWhiteSpace(Name);

    public override Supplier ToItem() => new() { Id = Id, Name = Name.Trim() };

    protected override int IdOf(Supplier item) => item.Id;

    protected override void Show(Supplier stored) => Name = stored.Name;

    protected override bool DiffersFrom(Supplier stored) => Name.Trim() != stored.Name;
}
