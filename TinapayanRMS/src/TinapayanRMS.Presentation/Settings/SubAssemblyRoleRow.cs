using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// A row of Settings' Roles table: a role's name and its two ticks, Product-owned and Into other sections, neither of
/// which the Packaging role takes. Its place is the row's in the table.
/// </summary>
public sealed class SubAssemblyRoleRow : LookupTableRow<SubAssemblyRole>
{
    private bool _isProductOwned;
    /// <summary>
    /// A section in this role made in a product (new, copied, or Make a Copy) stays that product's own: edited in its
    /// recipe, not on the Sub-Assemblies screen, and copied rather than linked by other products.
    /// </summary>
    public bool IsProductOwned
    {
        get => _isProductOwned;
        set => RaiseAndSetIfChanged(ref _isProductOwned, value);
    }

    private bool _canGoIntoOtherSections;
    /// <summary>
    /// A section in this role can be a line of another of its product's sections, as a sponge goes into the dough. Unticking
    /// it is refused while a product has one on another's lines.
    /// </summary>
    public bool CanGoIntoOtherSections
    {
        get => _canGoIntoOtherSections;
        set => RaiseAndSetIfChanged(ref _canGoIntoOtherSections, value);
    }

    /// <summary>
    /// Whether it's the Packaging role, which holds packaging sets from the Sub-Assemblies screen: neither tick is for it,
    /// and it can't be deleted.
    /// </summary>
    public bool IsPackaging => Stored?.IsPackaging ?? false;

    /// <summary>Whether its ticks can be changed: not the Packaging role's.</summary>
    public bool CanTick => !IsPackaging;

    /// <summary>Its place as stored; a new row's goes after the others.</summary>
    public int SortOrder => Stored?.SortOrder ?? int.MaxValue;

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && !IsProductOwned && !CanGoIntoOtherSections;

    public override SubAssemblyRole ToItem() => new()
    {
        Id = Id,
        Name = Name.Trim(),
        SortOrder = Stored?.SortOrder ?? 0,
        IsPackaging = IsPackaging,
        IsProductOwned = IsProductOwned,
        CanGoIntoOtherSections = CanGoIntoOtherSections,
    };

    protected override int IdOf(SubAssemblyRole item) => item.Id;

    protected override void Show(SubAssemblyRole stored)
    {
        Name = stored.Name;
        IsProductOwned = stored.IsProductOwned;
        CanGoIntoOtherSections = stored.CanGoIntoOtherSections;
    }

    protected override bool DiffersFrom(SubAssemblyRole stored) =>
        Name.Trim() != stored.Name || IsProductOwned != stored.IsProductOwned || CanGoIntoOtherSections != stored.CanGoIntoOtherSections;
}
