using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>
/// Stock → Adjustments (SOP-PRD-001, section 7): a Stock Adjustment Request raised by a Storekeeper when a count differs
/// from its card, or finds a lot no card has yet, investigated by a Production Planner, approved or declined by Upper Management, and posted by a
/// Storekeeper, which is when the card changes. The list beside it shows each request's step.
/// </summary>
public sealed class AdjustmentsState : ScreenState
{
    private readonly IStockRepository _stock;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;
    private IReadOnlyList<StaffMember> _staffList = [];

    public AdjustmentsState(IStockRepository stock, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _stock = stock;
        _staff = staff;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        RaiseCommand = new ScreenCommand(() => RunSafelyAsync(RaiseAsync), () => RaisedBy is not null && Counted is not null && (IsNewLot ? NewMaterial is not null && NewLot.Trim().Length > 0 : LotToRaise is not null));
        InvestigateCommand = new ScreenCommand(() => RunSafelyAsync(InvestigateAsync), () => Step == AdjustmentStep.ToInvestigate && Investigator is not null && Cause.Trim().Length > 0);
        ApproveCommand = new ScreenCommand(() => RunSafelyAsync(() => DecideAsync(true)), () => Step == AdjustmentStep.ToDecide && Decider is not null);
        DeclineCommand = new ScreenCommand(() => RunSafelyAsync(() => DecideAsync(false)), () => Step == AdjustmentStep.ToDecide && Decider is not null);
        PostCommand = new ScreenCommand(() => RunSafelyAsync(PostAsync), () => Step == AdjustmentStep.ToPost && Poster is not null);
    }

    private IReadOnlyList<StockAdjustment> _adjustments = [];

    public IReadOnlyList<StockAdjustment> Adjustments
    {
        get => _adjustments;
        private set => RaiseAndSetIfChanged(ref _adjustments, value);
    }

    private StockAdjustment? _selected;

    public StockAdjustment? Selected
    {
        get => _selected;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selected, value))
            {
                Cause = value?.Cause ?? string.Empty;
                Refresh();
            }
        }
    }

    public AdjustmentStep? Step => Selected is { } adjustment ? StockAdjustmentRules.StepOf(adjustment) : null;

    // Raising one.
    private IReadOnlyList<StockLotRow> _lots = [];

    /// <summary>Every lot on a card, to raise a request against.</summary>
    public IReadOnlyList<StockLotRow> Lots
    {
        get => _lots;
        private set => RaiseAndSetIfChanged(ref _lots, value);
    }

    private StockLotRow? _lotToRaise;

    public StockLotRow? LotToRaise
    {
        get => _lotToRaise;
        set
        {
            if (RaiseAndSetIfChanged(ref _lotToRaise, value))
            {
                RaiseCommand.Refresh();
            }
        }
    }

    private bool _isNewLot;

    /// <summary>The lot counted is on no card yet: its material, number and expiry are typed as its label has them.</summary>
    public bool IsNewLot { get => _isNewLot; set => Set(ref _isNewLot, value); }

    private IReadOnlyList<StockMaterial> _materials = [];

    public IReadOnlyList<StockMaterial> Materials { get => _materials; private set => RaiseAndSetIfChanged(ref _materials, value); }

    private StockMaterial? _newMaterial;

    public StockMaterial? NewMaterial { get => _newMaterial; set => Set(ref _newMaterial, value); }

    private string _newLot = string.Empty;

    public string NewLot { get => _newLot; set => Set(ref _newLot, value ?? string.Empty); }

    private DateOnly? _newExpiry;

    /// <summary>The expiry on its label; null when it has none, as salt's.</summary>
    public DateOnly? NewExpiry { get => _newExpiry; set => Set(ref _newExpiry, value); }

    private void Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (RaiseAndSetIfChanged(ref field, value, name))
        {
            RaiseCommand.Refresh();
        }
    }

    private decimal? _counted;

    /// <summary>The grams counted on the shelf of that lot.</summary>
    public decimal? Counted
    {
        get => _counted;
        set
        {
            if (RaiseAndSetIfChanged(ref _counted, value))
            {
                RaiseCommand.Refresh();
            }
        }
    }

    private string? _raisedBy;

    public string? RaisedBy
    {
        get => _raisedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _raisedBy, value))
            {
                RaiseCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<string> _raisers = [];

    public IReadOnlyList<string> Raisers
    {
        get => _raisers;
        private set => RaiseAndSetIfChanged(ref _raisers, value);
    }

    // The picked request's steps.
    private string _cause = string.Empty;

    public string Cause
    {
        get => _cause;
        set
        {
            if (RaiseAndSetIfChanged(ref _cause, value ?? string.Empty))
            {
                InvestigateCommand.Refresh();
            }
        }
    }

    private string? _investigator;

    public string? Investigator
    {
        get => _investigator;
        set
        {
            if (RaiseAndSetIfChanged(ref _investigator, value))
            {
                InvestigateCommand.Refresh();
            }
        }
    }

    private string? _decider;

    public string? Decider
    {
        get => _decider;
        set
        {
            if (RaiseAndSetIfChanged(ref _decider, value))
            {
                ApproveCommand.Refresh();
                DeclineCommand.Refresh();
            }
        }
    }

    private string? _poster;

    public string? Poster
    {
        get => _poster;
        set
        {
            if (RaiseAndSetIfChanged(ref _poster, value))
            {
                PostCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<string> _planners = [];

    public IReadOnlyList<string> Planners
    {
        get => _planners;
        private set => RaiseAndSetIfChanged(ref _planners, value);
    }

    private IReadOnlyList<string> _deciders = [];

    /// <summary>Upper Management, less whoever raised or investigated the picked request.</summary>
    public IReadOnlyList<string> Deciders
    {
        get => _deciders;
        private set => RaiseAndSetIfChanged(ref _deciders, value);
    }

    private IReadOnlyList<string> _posters = [];

    public IReadOnlyList<string> Posters
    {
        get => _posters;
        private set => RaiseAndSetIfChanged(ref _posters, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand RaiseCommand { get; }

    public ScreenCommand InvestigateCommand { get; }

    public ScreenCommand ApproveCommand { get; }

    public ScreenCommand DeclineCommand { get; }

    public ScreenCommand PostCommand { get; }

    public void Pick(StockAdjustment adjustment) => Selected = adjustment;

    public static string StepText(StockAdjustment adjustment) => StockAdjustmentRules.StepText(StockAdjustmentRules.StepOf(adjustment));

    /// <summary>"+500 g" or "−1,500 g": the difference the request would post.</summary>
    public static string DifferenceText(StockAdjustment adjustment)
    {
        var difference = StockAdjustmentRules.DifferenceOf(adjustment);
        return (difference > 0m ? "+" : "−") + Math.Abs(difference).ToString("#,0.#", CultureInfo.CurrentCulture) + " g";
    }

    public static string StampText(string? by, DateTime? at) =>
        by is null ? string.Empty : $"{by}, {at!.Value.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture)}";

    private void Refresh()
    {
        Deciders = Selected is { } adjustment
            ? [.. StaffRules.Holding(_staffList, StaffRoles.UpperManagement)
                .Where(n => !string.Equals(n, adjustment.RaisedBy, StringComparison.OrdinalIgnoreCase) && !string.Equals(n, adjustment.InvestigatedBy, StringComparison.OrdinalIgnoreCase))]
            : [];
        RaisePropertyChanged(nameof(Step));
        InvestigateCommand.Refresh();
        ApproveCommand.Refresh();
        DeclineCommand.Refresh();
        PostCommand.Refresh();
    }

    private async Task ReadAsync()
    {
        var adjustments = await _stock.GetAdjustmentsAsync(CancellationToken.None);
        var lots = await _stock.GetLotsAsync(CancellationToken.None);
        var materials = await _stock.GetMaterialsAsync(CancellationToken.None);
        _staffList = await _staff.GetAllAsync(CancellationToken.None);
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        ApplyRefresh(() =>
        {
            Materials = materials;
            Raisers = Posters = StaffRules.Holding(_staffList, StockRules.Custodian);
            Adjustments = adjustments;
            Lots = [.. lots.Select(l => new StockLotRow(l, StockRules.UrgencyOf(l.Expiry, today)))];
            Planners = StaffRules.Holding(_staffList, StaffRoles.ProductionPlanner);
            if (LotToRaise is { } lot)
            {
                LotToRaise = Lots.FirstOrDefault(l => l.Key == lot.Key && l.Lot.MaterialId == lot.Lot.MaterialId);
            }

            var keep = Selected?.Id;
            _selected = null;
            Selected = adjustments.FirstOrDefault(a => a.Id == keep);
        });
    }

    private async Task RaiseAsync()
    {
        var now = _clock.GetLocalNow().DateTime;
        var newExpiry = NewExpiry ?? StockMovement.NoExpiry;
        var lot = IsNewLot
            ? new StockLot(NewMaterial!.Id, NewMaterial.Name, StockRules.TidyNewLot(NewLot, newExpiry, DateOnly.FromDateTime(now)), newExpiry, 0m)
            : LotToRaise!.Lot;
        var number = await _stock.RaiseAdjustmentAsync(lot, Counted!.Value, RaisedBy!, now, CancellationToken.None);
        (Counted, LotToRaise, NewMaterial, NewLot, NewExpiry) = (null, null, null, string.Empty, null);
        await ReadAsync();
        Selected = Adjustments.FirstOrDefault(a => a.Number == number);
        SuccessMessage = $"{number} was raised for {lot.MaterialName}, lot {lot.Lot}{(IsNewLot && lot.Expiry == StockMovement.NoExpiry ? ", with no expiry" : string.Empty)}. The Production Planner investigates it next.";
    }

    private async Task InvestigateAsync()
    {
        var adjustment = Selected!;
        await _stock.InvestigateAdjustmentAsync(adjustment.Id, adjustment.Version, Cause, Investigator!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        await ReadAsync();
        SuccessMessage = $"{adjustment.Number}'s cause was written down. Upper Management decides it next.";
    }

    private async Task DecideAsync(bool approved)
    {
        var adjustment = Selected!;
        await _stock.DecideAdjustmentAsync(adjustment.Id, adjustment.Version, approved, Decider!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        Decider = null;
        await ReadAsync();
        SuccessMessage = approved ? $"{adjustment.Number} was approved. A Storekeeper posts it to the card." : $"{adjustment.Number} was declined: the card stays as it is.";
    }

    private async Task PostAsync()
    {
        var adjustment = Selected!;
        await _stock.PostAdjustmentAsync(adjustment.Id, adjustment.Version, Poster!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        Poster = null;
        await ReadAsync();
        SuccessMessage = $"{adjustment.Number} was posted: {DifferenceText(adjustment)} on the card for {adjustment.MaterialName}, lot {adjustment.Lot}.";
    }
}
