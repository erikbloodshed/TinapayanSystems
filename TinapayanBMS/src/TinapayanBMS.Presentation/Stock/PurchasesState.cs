using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>
/// Stock → Purchases (SOP-PRD-001, step 7, control C6): a purchase raised by the P&amp;W Officer for a Material Requirement's
/// shortfall, approved or declined by Upper Management (never whoever raised it), then placed by the P&amp;W Officer at the
/// supplier's confirmed price; a price above what was approved goes back to Upper Management. What's received against each
/// line shows beside it.
/// </summary>
public sealed class PurchasesState : ScreenState
{
    private readonly IPurchaseRepository _purchases;
    private readonly IMaterialRequirementRepository _requirements;
    private readonly IStockRepository _stock;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;
    private IReadOnlyList<StaffMember> _staffList = [];
    private IReadOnlyDictionary<int, StockMaterial> _materials = new Dictionary<int, StockMaterial>();

    public PurchasesState(
        IPurchaseRepository purchases, IMaterialRequirementRepository requirements, IStockRepository stock, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _purchases = purchases;
        _requirements = requirements;
        _stock = stock;
        _staff = staff;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        RaiseCommand = new ScreenCommand(
            () => RunSafelyAsync(RaiseAsync),
            () => RequirementToBuy is not null && RaisedBy is not null && Supplier.Trim().Length > 0 && NeededBy is not null);
        ApproveCommand = new ScreenCommand(() => RunSafelyAsync(() => DecideAsync(true)), () => Step == PurchaseStep.ToApprove && Decider is not null);
        DeclineCommand = new ScreenCommand(() => RunSafelyAsync(() => DecideAsync(false)), () => Step == PurchaseStep.ToApprove && Decider is not null);
        PlaceCommand = new ScreenCommand(() => RunSafelyAsync(PlaceAsync), () => Step == PurchaseStep.ToOrder && OrderedBy is not null && ConfirmedCost is not null);
    }

    private IReadOnlyList<PurchaseView> _list = [];

    public IReadOnlyList<PurchaseView> Purchases
    {
        get => _list;
        private set => RaiseAndSetIfChanged(ref _list, value);
    }

    private PurchaseView? _selected;

    public PurchaseView? Selected
    {
        get => _selected;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selected, value))
            {
                ConfirmedCost = value?.Purchase.EstimatedCost;
                Deciders = value is null
                    ? []
                    : [.. StaffRules.Holding(_staffList, StaffRoles.UpperManagement).Where(n => !string.Equals(n, value.Purchase.RaisedBy, StringComparison.OrdinalIgnoreCase))];
                RaisePropertyChanged(nameof(Step));
                ApproveCommand.Refresh();
                DeclineCommand.Refresh();
                PlaceCommand.Refresh();
            }
        }
    }

    public PurchaseStep? Step => Selected is { } view ? PurchaseRules.StepOf(view.Purchase) : null;

    // Raising one.
    private IReadOnlyList<MaterialRequirement> _requirementsToBuy = [];

    /// <summary>The requirements, both stores counted, with a short material on no purchase yet.</summary>
    public IReadOnlyList<MaterialRequirement> RequirementsToBuy
    {
        get => _requirementsToBuy;
        private set => RaiseAndSetIfChanged(ref _requirementsToBuy, value);
    }

    private MaterialRequirement? _requirementToBuy;

    public MaterialRequirement? RequirementToBuy
    {
        get => _requirementToBuy;
        set
        {
            if (RaiseAndSetIfChanged(ref _requirementToBuy, value))
            {
                Drafts = value is null ? [] : PurchaseRules.Drafts(value, _materials);
                RaisePropertyChanged(nameof(DraftsText));
                NeededBy ??= value?.ProductionDay.AddDays(-1);
                RaiseCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<PurchaseLine> _drafts = [];

    /// <summary>What the picked requirement's shortfall would be bought as.</summary>
    public IReadOnlyList<PurchaseLine> Drafts
    {
        get => _drafts;
        private set => RaiseAndSetIfChanged(ref _drafts, value);
    }

    public string DraftsText => Drafts.Count == 0 ? string.Empty : string.Join(", ", Drafts.Select(d => $"{d.MaterialName} {d.BuyText}"));

    private string _supplier = string.Empty;

    public string Supplier
    {
        get => _supplier;
        set
        {
            if (RaiseAndSetIfChanged(ref _supplier, value ?? string.Empty))
            {
                RaiseCommand.Refresh();
            }
        }
    }

    private DateOnly? _neededBy;

    public DateOnly? NeededBy
    {
        get => _neededBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _neededBy, value))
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

    // The picked purchase's steps.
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

    private string _declineReason = string.Empty;

    public string DeclineReason
    {
        get => _declineReason;
        set => RaiseAndSetIfChanged(ref _declineReason, value ?? string.Empty);
    }

    private decimal? _confirmedCost;

    public decimal? ConfirmedCost
    {
        get => _confirmedCost;
        set
        {
            if (RaiseAndSetIfChanged(ref _confirmedCost, value))
            {
                PlaceCommand.Refresh();
            }
        }
    }

    private string? _orderedBy;

    public string? OrderedBy
    {
        get => _orderedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _orderedBy, value))
            {
                PlaceCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<string> _officers = [];

    public IReadOnlyList<string> Officers
    {
        get => _officers;
        private set => RaiseAndSetIfChanged(ref _officers, value);
    }

    private IReadOnlyList<string> _deciders = [];

    /// <summary>Upper Management, less whoever raised the picked purchase.</summary>
    public IReadOnlyList<string> Deciders
    {
        get => _deciders;
        private set => RaiseAndSetIfChanged(ref _deciders, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand RaiseCommand { get; }

    public ScreenCommand ApproveCommand { get; }

    public ScreenCommand DeclineCommand { get; }

    public ScreenCommand PlaceCommand { get; }

    public void Pick(PurchaseView purchase) => Selected = purchase;

    /// <summary>"To approve", "Ordered", "Received": where a purchase is, received once every line has come in.</summary>
    public static string StepText(PurchaseView view) =>
        view.IsReceived && PurchaseRules.StepOf(view.Purchase) == PurchaseStep.Ordered ? "Received" : PurchaseRules.StepText(PurchaseRules.StepOf(view.Purchase));

    public static string RequirementText(MaterialRequirement requirement) =>
        $"{requirement.Number} · {requirement.ScheduleNumber} · {requirement.ProductionDay.ToString("ddd d MMM", CultureInfo.CurrentCulture)}";

    public static string StampText(string? by, DateTime? at) =>
        by is null ? string.Empty : $"{by}, {at!.Value.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture)}";

    private async Task ReadAsync()
    {
        var purchases = await _purchases.GetAllAsync(CancellationToken.None);
        var requirements = await _requirements.GetAllAsync(CancellationToken.None);
        var materials = await _stock.GetMaterialsAsync(CancellationToken.None);
        _staffList = await _staff.GetAllAsync(CancellationToken.None);
        ApplyRefresh(() =>
        {
            _materials = materials.ToDictionary(m => m.Id);
            Purchases = purchases;
            RequirementsToBuy =
            [
                .. requirements.Where(r => r.Lines.Any(l => l.PurchaseNumber is null && MaterialRequirementRules.ShortfallOf(l) > 0m)),
            ];
            var keepRequirement = RequirementToBuy?.Id;
            _requirementToBuy = null;
            RequirementToBuy = RequirementsToBuy.FirstOrDefault(r => r.Id == keepRequirement);
            Officers = StaffRules.Holding(_staffList, StaffRoles.PurchasingAndWarehouseOfficer);
            var keep = Selected?.Purchase.Id;
            _selected = null;
            Selected = purchases.FirstOrDefault(p => p.Purchase.Id == keep);
        });
        RaisePropertyChanged(nameof(DraftsText));
    }

    private async Task RaiseAsync()
    {
        var requirement = RequirementToBuy!;
        var number = await _purchases.RaiseAsync(
            new Purchase
            {
                RaisedAt = _clock.GetLocalNow().DateTime, RaisedBy = RaisedBy!, Supplier = Supplier, NeededBy = NeededBy!.Value,
                MaterialRequirementId = requirement.Id, Lines = [.. Drafts],
            },
            CancellationToken.None);
        Supplier = string.Empty;
        NeededBy = null;
        RequirementToBuy = null;
        await ReadAsync();
        Selected = Purchases.FirstOrDefault(p => p.Purchase.Number == number);
        SuccessMessage = $"{number} was raised for {requirement.Number}'s shortfall. Upper Management approves it before it's ordered.";
    }

    private async Task DecideAsync(bool approved)
    {
        var purchase = Selected!.Purchase;
        await _purchases.DecideAsync(purchase.Id, purchase.Version, approved, DeclineReason, Decider!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        Decider = null;
        DeclineReason = string.Empty;
        await ReadAsync();
        SuccessMessage = approved ? $"{purchase.Number} was approved. The P&W Officer places it." : $"{purchase.Number} was declined.";
    }

    private async Task PlaceAsync()
    {
        var purchase = Selected!.Purchase;
        var cost = ConfirmedCost!.Value;
        var placed = await _purchases.PlaceAsync(purchase.Id, purchase.Version, cost, OrderedBy!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        OrderedBy = null;
        await ReadAsync();
        SuccessMessage = placed
            ? $"{purchase.Number} was placed with {purchase.Supplier} at {PurchaseRules.Money(cost)}. Receive it against the purchase on Receiving."
            : $"{purchase.Supplier}'s price of {PurchaseRules.Money(cost)} is above the {PurchaseRules.Money(purchase.EstimatedCost)} approved, so {purchase.Number} goes back to Upper Management at that price before it's ordered.";
    }
}
