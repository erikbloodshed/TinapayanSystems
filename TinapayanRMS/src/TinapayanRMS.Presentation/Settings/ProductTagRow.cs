using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>A row of Settings' Product Tags table: a tag's name.</summary>
public sealed class ProductTagRow : LookupTableRow<ProductTag>
{
    public override bool IsBlank => string.IsNullOrWhiteSpace(Name);

    public override ProductTag ToItem() => new() { Id = Id, Name = Name.Trim() };

    protected override int IdOf(ProductTag item) => item.Id;

    protected override void Show(ProductTag stored) => Name = stored.Name;

    protected override bool DiffersFrom(ProductTag stored) => Name.Trim() != stored.Name;
}
