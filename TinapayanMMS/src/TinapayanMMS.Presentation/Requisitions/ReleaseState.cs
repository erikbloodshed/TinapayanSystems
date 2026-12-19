using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Requisitions;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Requisitions;

/// <summary>The releases' use cases, making each requisition form's Release panel (RequisitionsState).</summary>
public sealed class Releasing(IReleaseQueries queries, IReleaseEditor editor, ILogger logger)
{
    internal ReleaseState For(RequisitionForm form) => new(queries, editor, form, logger);
}

/// <summary>
/// A requisition's Release panel (RequisitionForm): the places proposed for every line, where it's issued from first
/// (ReleaseRules.ProposePlaces, docs/adr/0049), typed over straight in their table, then posted as a release, MIS, at
/// once: all of each line, never part (docs/adr/0041). A non-stocked item's line (docs/adr/0047) takes nothing out of
/// stock: it's released for the record.
/// </summary>
public sealed class ReleaseState : ScreenState
{
    private readonly IReleaseQueries _queries;
    private readonly IReleaseEditor _editor;
    private readonly RequisitionForm _form;

    internal ReleaseState(IReleaseQueries queries, IReleaseEditor editor, RequisitionForm form, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _form = form;
        NewRow = () => new ReleasePickRow(this);
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        PostCommand = new ScreenCommand(
            () => RunWithConfirmationAsync(BelowZeroWarning() + PostQuestion, PostAsync),
            () => Plan is not null && Rows.Any(r => !r.IsBlank));
        RemoveRowCommand = ScreenCommand.Of(() => Rows.Remove(SelectedRow!), () => SelectedRow is not null);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand PostCommand { get; }

    public ScreenCommand RemoveRowCommand { get; }

    private string PostQuestion => $"Release {_form.Number ?? "this requisition"}? It takes what it releases out of stock and can't be changed after.";

    private ReleasePlan? _plan;

    /// <summary>What's still to be released, line by line, with each item's places; null until it's read.</summary>
    public ReleasePlan? Plan { get => _plan; private set => RaiseAndSetIfChanged(ref _plan, value); }

    public ObservableCollection<ReleasePickRow> Rows { get; } = [];

    public Func<ReleasePickRow> NewRow { get; }

    private ReleasePickRow? _selectedRow;

    public ReleasePickRow? SelectedRow { get => _selectedRow; set => RaiseAndSetIfChanged(ref _selectedRow, value); }

    private DateOnly? _releasedOn;

    public DateOnly? ReleasedOn { get => _releasedOn; set => RaiseAndSetIfChanged(ref _releasedOn, value); }

    private string _receivedBy = string.Empty;

    /// <summary>Who takes the materials from the warehouse, by name.</summary>
    public string ReceivedBy { get => _receivedBy; set => RaiseAndSetIfChanged(ref _receivedBy, value ?? string.Empty); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    /// <summary>The requisition's lines still to be released: what a row picks from.</summary>
    public IReadOnlyList<ReleasePlanLine> Lines => Plan?.Lines ?? [];

    /// <summary>Where the requisition is released from: a place anywhere else is flagged.</summary>
    internal int IssueFromLocationId => _form.IssueFrom?.Id ?? 0;

    public string ItemOf(ReleasePlanLine line) => _form.Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?";

    /// <summary>The item's standard unit, which a release counts in: "kg".</summary>
    public string UnitOf(ReleasePlanLine? line) =>
        line is not null && _form.Choices.Items.FirstOrDefault(i => i.Id == line.ItemId) is { } item
            ? _form.Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty
            : string.Empty;

    public static IReadOnlyList<StockAtPlace> PlacesFor(ReleasePickRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Line?.Places ?? [];
    }

    /// <summary>A place as a row picks it: "Warehouse/A1 · 30 kg".</summary>
    public string PlaceText(StockAtPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return $"{place.Place} · {place.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitOf(Lines.FirstOrDefault(l => l.ItemId == place.ItemId))}";
    }

    /// <summary>Each line's item, what's still to be released, and what the rows take of it: "Flour: 60 kg to release, 50 kg picked".</summary>
    public IEnumerable<(string Text, bool IsShort)> Totals => Lines.Select(line =>
    {
        var picked = Rows.Where(r => r.Line == line).Sum(r => r.Quantity ?? 0m);
        var unit = UnitOf(line);
        return ($"{ItemOf(line)}: {line.Remaining.ToString("#,0.####", CultureInfo.CurrentCulture)} {unit} to release, "
            + $"{picked.ToString("#,0.####", CultureInfo.CurrentCulture)} {unit} picked", picked < line.Remaining - UnitConversionRules.RoundingOf(line.UomFactor));
    });

    /// <summary>
    /// What the rows take of an item beyond what's at a place, where the shop allows negative stock: the warning that goes
    /// before the question (StockRules.BelowZeroWarning), empty where nothing goes below 0 or the shop doesn't allow it,
    /// as the server then refuses the posting anyway (docs/adr/0022). Rows on one item at one place count together.
    /// </summary>
    private string BelowZeroWarning()
    {
        if (Plan is not { AllowsNegativeStock: true })
        {
            return string.Empty;
        }

        var below = Rows
            .Where(r => r is { IsBlank: false, Place: not null })
            .GroupBy(r => (r.Place!.ItemId, r.Place!.LocationId, r.Place!.Sublocation.ToUpperInvariant()))
            .Select(g => (Place: g.First().Place!, Taking: g.Sum(r => r.Quantity ?? 0m)))
            .Where(p => p.Taking > p.Place.Quantity)
            .Select(p => StockRules.BelowZeroLine(
                ItemNameOf(p.Place.ItemId), p.Place.Place, p.Place.Quantity, p.Taking,
                UnitOf(Lines.FirstOrDefault(l => l.ItemId == p.Place.ItemId))))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

    private string ItemNameOf(int itemId) => _form.Choices.Items.FirstOrDefault(i => i.Id == itemId)?.Name ?? "?";

    private async Task LoadAsync()
    {
        var plan = await _queries.GetPlanAsync(_form.EditingId, CancellationToken.None);
        Plan = plan;
        Rows.Clear();
        foreach (var line in plan.Lines)
        {
            foreach (var pick in line.Proposed)
            {
                var row = NewRow();
                row.Line = line;
                row.Place = line.Places.FirstOrDefault(p => p.LocationId == pick.LocationId && p.Sublocation == pick.Sublocation);
                row.Quantity = pick.Quantity;
                Rows.Add(row);
            }
        }

        ReleasedOn = _form.Today;
        ReceivedBy = string.Empty;
        Remarks = string.Empty;
        SelectedRow = null;
        RaisePropertyChanged(nameof(Lines));
    }

    private async Task PostAsync()
    {
        var plan = Plan!;
        await _editor.PostAsync(
            new ReleaseRequest(
                plan.RequisitionId, plan.SavedAt, ReleasedOn ?? _form.Today, ReceivedBy.Trim(), string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(),
                [.. Rows.Where(r => !r.IsBlank).Select(PickOf)]),
            CancellationToken.None);
        var earlier = (await _queries.GetPlanAsync(plan.RequisitionId, CancellationToken.None)).Earlier;
        var number = earlier.Count == 0 ? null : earlier[^1].Number;
        await _form.ReleasedAsync(number);
    }

    // A row as the release takes it: a place, or, a non-stocked item's (docs/adr/0047), where the requisition is issued
    // from. A stocked row with no place picked sends none, which the server refuses, naming it.
    private ReleasePick PickOf(ReleasePickRow r) => r.IsStocked
        ? new(r.Line?.RequisitionLineId ?? 0, r.Place?.LocationId ?? 0, r.Place?.Sublocation ?? string.Empty, r.Quantity ?? 0m)
        : new(r.Line!.RequisitionLineId, IssueFromLocationId, string.Empty, r.Quantity ?? 0m);
}

/// <summary>A release's row: one of the requisition's lines, a place its item is at, and how much, in standard units.</summary>
public sealed class ReleasePickRow : ObservableRow
{
    private readonly ReleaseState _release;

    internal ReleasePickRow(ReleaseState release) => _release = release;

    private ReleasePlanLine? _line;

    public ReleasePlanLine? Line
    {
        get => _line;
        set
        {
            if (RaiseAndSetIfChanged(ref _line, value) && Place is { } place && place.ItemId != value?.ItemId)
            {
                Place = null;
            }
        }
    }

    private StockAtPlace? _place;

    public StockAtPlace? Place
    {
        get => _place;
        set
        {
            if (RaiseAndSetIfChanged(ref _place, value))
            {
                RaisePropertyChanged(nameof(IsElsewhere));
            }
        }
    }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    /// <summary>Whether its line's item is stocked (docs/adr/0047): one that isn't takes nothing from a place.</summary>
    public bool IsStocked => Line?.IsStocked ?? true;

    /// <summary>Whether its place is away from where the requisition is released from.</summary>
    public bool IsElsewhere => Place is { } place && place.LocationId != _release.IssueFromLocationId;

    public bool IsBlank => Line is null && Place is null && Quantity is null;
}
