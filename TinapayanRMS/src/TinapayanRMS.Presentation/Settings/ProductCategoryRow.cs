using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// A row of Settings' Product Categories table, typed straight into: a stored category (<see cref="Id"/> above 0) or one
/// not saved yet. It keeps the category as last read (<see cref="Load"/>), so it can tell whether it was changed since;
/// a percentage left blank is the shop-wide one, or Costing Defaults'.
/// </summary>
public sealed class ProductCategoryRow : ObservableRow
{
    private ProductCategory? _stored;

    /// <param name="stored">The category as stored; null for a new row.</param>
    public ProductCategoryRow(ProductCategory? stored = null)
    {
        if (stored is not null)
        {
            Load(stored);
        }
    }

    /// <summary>The stored category's id; 0 for a row not saved yet.</summary>
    public int Id => _stored?.Id ?? 0;

    /// <summary>Whether the row isn't saved yet.</summary>
    public bool IsNew => _stored is null;

    private string _name = string.Empty;
    public string Name
    {
        get => _name;
        set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
    }

    private decimal? _wastagePercent;
    /// <summary>The Wastage % the category's products are priced with; null (blank) for the shop-wide one.</summary>
    public decimal? WastagePercent
    {
        get => _wastagePercent;
        set => RaiseAndSetIfChanged(ref _wastagePercent, value);
    }

    private decimal? _laborPercent;
    /// <summary>The Labor % its new products start with; null (blank) for Costing Defaults'.</summary>
    public decimal? LaborPercent
    {
        get => _laborPercent;
        set => RaiseAndSetIfChanged(ref _laborPercent, value);
    }

    private decimal? _overheadPercent;
    /// <summary>The Overhead % its new products start with; null (blank) for Costing Defaults'.</summary>
    public decimal? OverheadPercent
    {
        get => _overheadPercent;
        set => RaiseAndSetIfChanged(ref _overheadPercent, value);
    }

    private decimal? _administrativePercent;
    /// <summary>The Administrative % its new products start with; null (blank) for Costing Defaults'.</summary>
    public decimal? AdministrativePercent
    {
        get => _administrativePercent;
        set => RaiseAndSetIfChanged(ref _administrativePercent, value);
    }

    private decimal? _markupPercent;
    /// <summary>The Markup % its new products start with; null (blank) for Costing Defaults'.</summary>
    public decimal? MarkupPercent
    {
        get => _markupPercent;
        set => RaiseAndSetIfChanged(ref _markupPercent, value);
    }

    private decimal? _markupFloorPercent;
    /// <summary>The Warn Below % its products are flagged with; null (blank) for Costing Defaults'.</summary>
    public decimal? MarkupFloorPercent
    {
        get => _markupFloorPercent;
        set => RaiseAndSetIfChanged(ref _markupFloorPercent, value);
    }

    /// <summary>Whether nothing is typed in it: a new row like that is left out of a Save.</summary>
    public bool IsBlank =>
        string.IsNullOrWhiteSpace(Name) && WastagePercent is null && LaborPercent is null && OverheadPercent is null
        && AdministrativePercent is null && MarkupPercent is null && MarkupFloorPercent is null;

    /// <summary>
    /// Whether Save has something to write for it: a new row with anything typed in it, or a stored one that differs from
    /// the category as last read (a name differing only in the spaces around it doesn't).
    /// </summary>
    public bool IsChanged => _stored is not { } stored
        ? !IsBlank
        : Name.Trim() != stored.Name || WastagePercent != stored.WastagePercent || LaborPercent != stored.LaborPercent
            || OverheadPercent != stored.OverheadPercent || AdministrativePercent != stored.AdministrativePercent
            || MarkupPercent != stored.MarkupPercent || MarkupFloorPercent != stored.MarkupFloorPercent;

    /// <summary>Shows <paramref name="stored"/>, as stored, and takes it as what a change is told from.</summary>
    public void Load(ProductCategory stored)
    {
        _stored = stored;
        Name = stored.Name;
        WastagePercent = stored.WastagePercent;
        LaborPercent = stored.LaborPercent;
        OverheadPercent = stored.OverheadPercent;
        AdministrativePercent = stored.AdministrativePercent;
        MarkupPercent = stored.MarkupPercent;
        MarkupFloorPercent = stored.MarkupFloorPercent;
    }

    /// <summary>The category as the row has it, for Save to check and write: under its id, 0 for a new one.</summary>
    public ProductCategory ToCategory() => new()
    {
        Id = Id,
        Name = Name.Trim(),
        WastagePercent = WastagePercent,
        LaborPercent = LaborPercent,
        OverheadPercent = OverheadPercent,
        AdministrativePercent = AdministrativePercent,
        MarkupPercent = MarkupPercent,
        MarkupFloorPercent = MarkupFloorPercent,
    };
}
