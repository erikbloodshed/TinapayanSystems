using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>A row of Settings' Kits table: a kit's name. Its place is the row's in the table.</summary>
public sealed class KitRow : LookupTableRow<Kit>
{
    /// <summary>Its place as stored; a new row's goes after the others.</summary>
    public int SortOrder => Stored?.SortOrder ?? int.MaxValue;

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name);

    public override Kit ToItem() => new() { Id = Id, Name = Name.Trim(), SortOrder = Stored?.SortOrder ?? 0 };

    protected override int IdOf(Kit item) => item.Id;

    protected override void Show(Kit stored) => Name = stored.Name;

    protected override bool DiffersFrom(Kit stored) => Name.Trim() != stored.Name;
}
