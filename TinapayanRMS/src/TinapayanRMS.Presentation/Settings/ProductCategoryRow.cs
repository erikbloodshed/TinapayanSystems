using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// A row of Settings' Product Categories table: a category's name and its percentages, each blank (null) for the
/// business-wide one, or Costing Defaults'.
/// </summary>
public sealed class ProductCategoryRow : LookupTableRow<ProductCategory>
{
    private decimal? _wastagePercent;
    /// <summary>The Wastage % the category's products are priced with; null (blank) for the business-wide one.</summary>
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

    public override bool IsBlank =>
        string.IsNullOrWhiteSpace(Name) && WastagePercent is null && LaborPercent is null && OverheadPercent is null
        && AdministrativePercent is null && MarkupPercent is null && MarkupFloorPercent is null;

    public override ProductCategory ToItem() => new()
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

    protected override int IdOf(ProductCategory item) => item.Id;

    protected override void Show(ProductCategory stored)
    {
        Name = stored.Name;
        WastagePercent = stored.WastagePercent;
        LaborPercent = stored.LaborPercent;
        OverheadPercent = stored.OverheadPercent;
        AdministrativePercent = stored.AdministrativePercent;
        MarkupPercent = stored.MarkupPercent;
        MarkupFloorPercent = stored.MarkupFloorPercent;
    }

    protected override bool DiffersFrom(ProductCategory stored) =>
        Name.Trim() != stored.Name || WastagePercent != stored.WastagePercent || LaborPercent != stored.LaborPercent
        || OverheadPercent != stored.OverheadPercent || AdministrativePercent != stored.AdministrativePercent
        || MarkupPercent != stored.MarkupPercent || MarkupFloorPercent != stored.MarkupFloorPercent;
}
