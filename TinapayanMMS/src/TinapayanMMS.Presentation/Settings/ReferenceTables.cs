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

public sealed class LocationRow : LookupTableRow<LocationDetail>
{
    private bool _isActive = true;

    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    private string _sublocations = string.Empty;

    /// <summary>The sublocations as typed, a comma between each: "A1, A2, B1".</summary>
    public string Sublocations
    {
        get => _sublocations;
        set => RaiseAndSetIfChanged(ref _sublocations, value ?? string.Empty);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Sublocations);

    public override LocationDetail ToItem() => new(Id, Name.Trim(), IsActive, Split(Sublocations));

    protected override int IdOf(LocationDetail item) => item.Id;

    protected override void Show(LocationDetail stored)
    {
        Name = stored.Name;
        IsActive = stored.IsActive;
        Sublocations = string.Join(", ", stored.Sublocations);
    }

    protected override bool DiffersFrom(LocationDetail stored) =>
        Name.Trim() != stored.Name || IsActive != stored.IsActive || !Split(Sublocations).SequenceEqual(stored.Sublocations);

    private static List<string> Split(string typed) => [.. typed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
}

/// <summary>Settings → Locations (docs/adr/0022). A stored location is never removed: it's made inactive.</summary>
public sealed class LocationsState(ILocationEditor editor, ILogger logger) : LookupTableState<LocationRow, LocationDetail>(editor, logger)
{
    protected override string SavedText => "Locations saved.";

    protected override LocationRow CreateRow() => new();

    protected override bool CanRemove(LocationRow row) => row.IsNew;

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete {Listed(names)}?";
}
