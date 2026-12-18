using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Items;

/// <summary>
/// An item's units on its form (<see cref="ItemForm"/>): the Standard Unit its stock is counted in, and the Purchasing
/// and Issuing Units it's bought and issued in, each with how many standard units one of it is. Each is picked by a
/// picker that also adds a unit typed that the shop doesn't keep yet (<see cref="UnitPicker"/>), as the Category picker
/// adds a category; what a change of the standard unit of a saved item asks is ItemForm.StandardUnit.cs's (docs/adr/0044).
/// </summary>
public sealed partial class ItemForm
{
    /// <summary>The Standard Unit picker: a unit typed that the shop doesn't keep yet is offered as a new one.</summary>
    public UnitPicker StandardUnitPicker { get; }

    /// <summary>The Purchasing Unit picker, which offers a new unit as the Standard Unit picker does.</summary>
    public UnitPicker PurchasingUnitPicker { get; }

    /// <summary>The Issuing Unit picker, which offers a new unit as the Standard Unit picker does.</summary>
    public UnitPicker IssuingUnitPicker { get; }

    /// <summary>What's typed into the Standard Unit picker, which it settles as it's left (UnitPicker).</summary>
    public string StandardUnitSearchText { get; set; } = string.Empty;

    /// <summary>What's typed into the Purchasing Unit picker.</summary>
    public string PurchasingUnitSearchText { get; set; } = string.Empty;

    /// <summary>What's typed into the Issuing Unit picker.</summary>
    public string IssuingUnitSearchText { get; set; } = string.Empty;

    /// <summary>
    /// Asks whether to add a unit typed into one of the unit pickers, starting with its name: the unit to add (its Id 0),
    /// or null if cancelled.
    /// </summary>
    public Interaction<string, UnitOfMeasureDetail?> PromptForNewUnit { get; } = new();

    // One of the three unit pickers, which differ only in the unit they hold and whether they may be left empty.
    private UnitPicker NewUnitPicker(
        Func<UnitOfMeasureDetail?> current, Func<UnitOfMeasureDetail?, Task> pickAsync, Func<string> typed, Action<string> showText, bool allowEmpty) =>
        new(current, pickAsync, () => Choices.Units, typed, showText, async name => await PromptForNewUnit.Handle(name),
            _view.AddUnitAsync, RunSafelyAsync, message => SuccessMessage = message, ex => ShowFailure(ex), allowEmpty);

    private UnitOfMeasureDetail? _standardUnit;

    public UnitOfMeasureDetail? StandardUnit
    {
        get => _standardUnit;
        set
        {
            var before = _standardUnit;
            if (RaiseAndSetIfChanged(ref _standardUnit, value))
            {
                // What one tin weighs isn't what a case does: typed again for the unit picked.
                if (before is not null && value?.Id != before.Id && !IsBusyApplying)
                {
                    Measurements = ItemMeasurements.None;
                }

                RaisePropertyChanged(nameof(PurchasingText));
                RaisePropertyChanged(nameof(IssuingText));
                RaisePropertyChanged(nameof(IsKeptByWeight));
            }
        }
    }

    private UnitOfMeasureDetail? _purchasingUnit;

    public UnitOfMeasureDetail? PurchasingUnit
    {
        get => _purchasingUnit;
        set
        {
            if (RaiseAndSetIfChanged(ref _purchasingUnit, value))
            {
                RaisePropertyChanged(nameof(PurchasingText));
            }
        }
    }

    private decimal? _purchasingFactor;

    public decimal? PurchasingFactor
    {
        get => _purchasingFactor;
        set
        {
            if (RaiseAndSetIfChanged(ref _purchasingFactor, value))
            {
                RaisePropertyChanged(nameof(PurchasingText));
            }
        }
    }

    private UnitOfMeasureDetail? _issuingUnit;

    public UnitOfMeasureDetail? IssuingUnit
    {
        get => _issuingUnit;
        set
        {
            if (RaiseAndSetIfChanged(ref _issuingUnit, value))
            {
                RaisePropertyChanged(nameof(IssuingText));
            }
        }
    }

    private decimal? _issuingFactor;

    public decimal? IssuingFactor
    {
        get => _issuingFactor;
        set
        {
            if (RaiseAndSetIfChanged(ref _issuingFactor, value))
            {
                RaisePropertyChanged(nameof(IssuingText));
            }
        }
    }
}
