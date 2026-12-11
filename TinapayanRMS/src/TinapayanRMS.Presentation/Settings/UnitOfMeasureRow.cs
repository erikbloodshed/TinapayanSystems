using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>A row of Settings' Units of Measure table: a unit's name, saved in lowercase, and its abbreviation.</summary>
public sealed class UnitOfMeasureRow : LookupTableRow<UnitOfMeasure>
{
    private string _abbreviation = string.Empty;
    public string Abbreviation
    {
        get => _abbreviation;
        set => RaiseAndSetIfChanged(ref _abbreviation, value ?? string.Empty);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Abbreviation);

    public override UnitOfMeasure ToItem() => new() { Id = Id, Name = Name.Trim(), Abbreviation = Abbreviation.Trim() };

    protected override int IdOf(UnitOfMeasure item) => item.Id;

    protected override void Show(UnitOfMeasure stored)
    {
        Name = stored.Name;
        Abbreviation = stored.Abbreviation;
    }

    // As saved: a name typed in capitals is the same name.
    protected override bool DiffersFrom(UnitOfMeasure stored) =>
        UnitOfMeasureRules.NormalizeName(Name) != stored.Name || UnitOfMeasureRules.NormalizeAbbreviation(Abbreviation) != stored.Abbreviation;
}
