using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// A row of Settings' Material Categories table: a category's name and whether it's for ingredients, made ingredients or
/// packaging. A new row starts as an ingredient one.
/// </summary>
public sealed class RawMaterialCategoryRow : LookupTableRow<RawMaterialCategory>
{
    private RawMaterialCategoryType _type = RawMaterialCategoryType.Ingredient;
    /// <summary>Whether the category is for ingredients, made ingredients or packaging: a material only goes in a category of its own type.</summary>
    public RawMaterialCategoryType Type
    {
        get => _type;
        set => RaiseAndSetIfChanged(ref _type, value);
    }

    // A type picked with no name isn't something typed: the add row's Type shows Ingredient until a name is.
    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && Type == RawMaterialCategoryType.Ingredient;

    public override RawMaterialCategory ToItem() => new() { Id = Id, Name = Name.Trim(), Type = Type };

    protected override int IdOf(RawMaterialCategory item) => item.Id;

    protected override void Show(RawMaterialCategory stored)
    {
        Name = stored.Name;
        Type = stored.Type;
    }

    protected override bool DiffersFrom(RawMaterialCategory stored) => Name.Trim() != stored.Name || Type != stored.Type;
}
