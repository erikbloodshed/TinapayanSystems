using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

public sealed class UnitOfMeasureRow : LookupTableRow<UnitOfMeasureDetail>
{
    private string _abbreviation = string.Empty;

    public string Abbreviation
    {
        get => _abbreviation;
        set => RaiseAndSetIfChanged(ref _abbreviation, value ?? string.Empty);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Abbreviation);

    public override UnitOfMeasureDetail ToItem() => new(Id, Name.Trim(), Abbreviation.Trim());

    protected override int IdOf(UnitOfMeasureDetail item) => item.Id;

    protected override void Show(UnitOfMeasureDetail stored)
    {
        Name = stored.Name;
        Abbreviation = stored.Abbreviation;
    }

    protected override bool DiffersFrom(UnitOfMeasureDetail stored) => Name.Trim() != stored.Name || Abbreviation.Trim() != stored.Abbreviation;
}

/// <summary>Settings → Units of Measure (docs/adr/0021).</summary>
public sealed class UnitsOfMeasureState(IUnitOfMeasureEditor editor, ILogger logger) : LookupTableState<UnitOfMeasureRow, UnitOfMeasureDetail>(editor, logger)
{
    protected override string SavedText => "Units of measure saved.";

    protected override UnitOfMeasureRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete {Listed(names)}? This can't be undone.";
}

public sealed class CategoryRow : LookupTableRow<CategoryDetail>
{
    private string _codeFormat = string.Empty;

    /// <summary>A run of # where the number goes, such as FLR-####; empty for codes typed by hand.</summary>
    public string CodeFormat
    {
        get => _codeFormat;
        set => RaiseAndSetIfChanged(ref _codeFormat, value ?? string.Empty);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(CodeFormat);

    public override CategoryDetail ToItem() => new(Id, Name.Trim(), string.IsNullOrWhiteSpace(CodeFormat) ? null : CodeFormat.Trim());

    protected override int IdOf(CategoryDetail item) => item.Id;

    protected override void Show(CategoryDetail stored)
    {
        Name = stored.Name;
        CodeFormat = stored.CodeFormat ?? string.Empty;
    }

    protected override bool DiffersFrom(CategoryDetail stored) => Name.Trim() != stored.Name || CodeFormat.Trim() != (stored.CodeFormat ?? string.Empty);
}

/// <summary>Settings → Categories, each with its code format.</summary>
public sealed class CategoriesState(ICategoryEditor editor, ILogger logger) : LookupTableState<CategoryRow, CategoryDetail>(editor, logger)
{
    protected override string SavedText => "Categories saved.";

    protected override CategoryRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete {Listed(names)}? This can't be undone.";
}

public sealed class DepartmentRow : LookupTableRow<DepartmentDetail>
{
    private bool _isActive = true;

    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name);

    public override DepartmentDetail ToItem() => new(Id, Name.Trim(), IsActive);

    protected override int IdOf(DepartmentDetail item) => item.Id;

    protected override void Show(DepartmentDetail stored)
    {
        Name = stored.Name;
        IsActive = stored.IsActive;
    }

    protected override bool DiffersFrom(DepartmentDetail stored) => Name.Trim() != stored.Name || IsActive != stored.IsActive;
}

/// <summary>
/// Settings → Departments (docs/adr/0026): who asks the warehouse for stock. A stored department is deleted only while no
/// requisition names it (IDepartmentEditor).
/// </summary>
public sealed class DepartmentsState(IDepartmentEditor editor, ILogger logger) : LookupTableState<DepartmentRow, DepartmentDetail>(editor, logger)
{
    protected override string SavedText => "Departments saved.";

    protected override DepartmentRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete {Listed(names)}?";
}

public sealed class TaxingSchemeRow : LookupTableRow<TaxingSchemeDetail>
{
    private string _taxName = string.Empty;

    /// <summary>What the tax is called on an order's totals: "VAT".</summary>
    public string TaxName
    {
        get => _taxName;
        set => RaiseAndSetIfChanged(ref _taxName, value ?? string.Empty);
    }

    private decimal? _rate;

    /// <summary>The rate, a percentage; empty is refused on Save.</summary>
    public decimal? Rate
    {
        get => _rate;
        set => RaiseAndSetIfChanged(ref _rate, value);
    }

    private bool _isActive = true;

    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(TaxName) && Rate is null;

    public override TaxingSchemeDetail ToItem() => new(Id, Name.Trim(), TaxName.Trim(), Rate ?? -1m, IsActive);

    protected override int IdOf(TaxingSchemeDetail item) => item.Id;

    protected override void Show(TaxingSchemeDetail stored)
    {
        Name = stored.Name;
        TaxName = stored.TaxName;
        Rate = stored.Rate;
        IsActive = stored.IsActive;
    }

    protected override bool DiffersFrom(TaxingSchemeDetail stored) =>
        Name.Trim() != stored.Name || TaxName.Trim() != stored.TaxName || Rate != stored.Rate || IsActive != stored.IsActive;
}

/// <summary>
/// Settings → Taxing Schemes (docs/adr/0042): what a purchase order is taxed at. A stored scheme is deleted only while no
/// supplier or order names it (ITaxingSchemeEditor).
/// </summary>
public sealed class TaxingSchemesState(ITaxingSchemeEditor editor, ILogger logger) : LookupTableState<TaxingSchemeRow, TaxingSchemeDetail>(editor, logger)
{
    protected override string SavedText => "Taxing schemes saved.";

    protected override TaxingSchemeRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete {Listed(names)}?";
}

public sealed class LocationRow : LookupTableRow<LocationDetail>
{
    private bool _isActive = true;

    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    private bool _isDefault;

    /// <summary>The shop's default location: ticking one row's unticks the others (<see cref="LocationsState.SetDefault"/>).</summary>
    public bool IsDefault
    {
        get => _isDefault;
        set => RaiseAndSetIfChanged(ref _isDefault, value);
    }

    private string _sublocations = string.Empty;

    /// <summary>The sublocations as typed, a comma between each: "A1, A2, B1".</summary>
    public string Sublocations
    {
        get => _sublocations;
        set => RaiseAndSetIfChanged(ref _sublocations, value ?? string.Empty);
    }

    private string _address = string.Empty;

    public string Address
    {
        get => _address;
        set => RaiseAndSetIfChanged(ref _address, value ?? string.Empty);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Sublocations) && string.IsNullOrWhiteSpace(Address);

    public override LocationDetail ToItem() => new(Id, Name.Trim(), IsActive, Split(Sublocations), Address.Trim(), IsDefault);

    protected override int IdOf(LocationDetail item) => item.Id;

    protected override void Show(LocationDetail stored)
    {
        Name = stored.Name;
        IsActive = stored.IsActive;
        IsDefault = stored.IsDefault;
        Sublocations = string.Join(", ", stored.Sublocations);
        Address = stored.Address;
    }

    protected override bool DiffersFrom(LocationDetail stored) =>
        Name.Trim() != stored.Name || IsActive != stored.IsActive || IsDefault != stored.IsDefault
        || !Split(Sublocations).SequenceEqual(stored.Sublocations) || Address.Trim() != stored.Address;

    private static List<string> Split(string typed) => [.. typed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
}

/// <summary>
/// Settings → Locations (docs/adr/0022). One row is the shop's default; a stored location is deleted only while nothing
/// uses it (ILocationEditor).
/// </summary>
public sealed class LocationsState(ILocationEditor editor, ILogger logger) : LookupTableState<LocationRow, LocationDetail>(editor, logger)
{
    protected override string SavedText => "Locations saved.";

    protected override LocationRow CreateRow() => new();

    /// <summary>Default ticked or unticked on a row: ticked, it's the only one; unticked, none is until another is ticked.</summary>
    public void SetDefault(LocationRow row, bool isDefault)
    {
        foreach (var other in Rows)
        {
            other.IsDefault = isDefault && other == row;
        }

        // The table's blank row isn't among the rows until something is typed into it.
        row.IsDefault = isDefault;
    }

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete {Listed(names)}?";
}
