using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>A line of the delivery being received: a material, its grams, lot and expiry, and whether it passed its check.</summary>
public sealed class ReceiptLineRow(int key) : ObservableState
{
    /// <summary>Its key in the table, for as long as the form is open.</summary>
    public int Key { get; } = key;

    private StockMaterial? _material;

    public StockMaterial? Material
    {
        get => _material;
        set
        {
            if (RaiseAndSetIfChanged(ref _material, value))
            {
                RaisePropertyChanged(nameof(BuyText));
            }
        }
    }

    private decimal _grams;

    public decimal Grams
    {
        get => _grams;
        set
        {
            if (RaiseAndSetIfChanged(ref _grams, value))
            {
                RaisePropertyChanged(nameof(BuyText));
            }
        }
    }

    private string _lot = string.Empty;

    public string Lot
    {
        get => _lot;
        set => RaiseAndSetIfChanged(ref _lot, value ?? string.Empty);
    }

    private DateOnly? _expiry;

    public DateOnly? Expiry
    {
        get => _expiry;
        set => RaiseAndSetIfChanged(ref _expiry, value);
    }

    private decimal? _temperature;

    public decimal? Temperature
    {
        get => _temperature;
        set => RaiseAndSetIfChanged(ref _temperature, value);
    }

    private bool _isAccepted = true;

    public bool IsAccepted
    {
        get => _isAccepted;
        set => RaiseAndSetIfChanged(ref _isAccepted, value);
    }

    private string _rejectReason = string.Empty;

    public string RejectReason
    {
        get => _rejectReason;
        set => RaiseAndSetIfChanged(ref _rejectReason, value ?? string.Empty);
    }

    /// <summary>"2 bags": the grams as the material is bought.</summary>
    public string BuyText => Material is { } m && Grams > 0m ? StockRules.BuyText(Grams, m.BuyUnit, m.GramsPerBuyUnit) : string.Empty;
}

/// <summary>
/// Receiving (SOP-PRD-001, step 8, control C7): a delivery checked against what was ordered and received into a primary
/// storage location by the P&amp;W Officer, or straight into pre-weigh by a Storekeeper; each line passed or rejected with
/// its reason. Posting numbers it and puts what passed onto the stock cards. Beside it, the latest receiving records.
/// </summary>
public sealed class ReceivingState : ScreenState
{
    private const int RecentCount = 50;

    private readonly IStockRepository _stock;
    private readonly IPurchaseRepository _purchases;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;
    private IReadOnlyList<StaffMember> _staffList = [];
    private int _nextKey;

    public ReceivingState(IStockRepository stock, IPurchaseRepository purchases, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _stock = stock;
        _purchases = purchases;
        _staff = staff;
        _clock = clock;
        _receivedAt = clock.GetLocalNow().DateTime;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        AddLineCommand = new ScreenCommand(() => RunSafelyAsync(AddLine));
        ReceiveCommand = new ScreenCommand(
            () => RunSafelyAsync(ReceiveAsync),
            () => Location is not null && ReceivedBy is not null && Supplier.Trim().Length > 0 && Lines.Count > 0);
        AddLine();
    }

    private IReadOnlyList<StockLocation> _locations = [];

    /// <summary>The locations in use, pre-weigh first.</summary>
    public IReadOnlyList<StockLocation> Locations
    {
        get => _locations;
        private set => RaiseAndSetIfChanged(ref _locations, value);
    }

    private StockLocation? _location;

    public StockLocation? Location
    {
        get => _location;
        set
        {
            if (RaiseAndSetIfChanged(ref _location, value))
            {
                Receivers = value is null ? [] : StaffRules.Holding(_staffList, StockRules.CustodianOf(value.Store));
                if (ReceivedBy is not null && !Receivers.Contains(ReceivedBy))
                {
                    ReceivedBy = null;
                }

                ReceiveCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<string> _receivers = [];

    /// <summary>Who may receive into the picked location: the P&amp;W Officer for primary storage, a Storekeeper for pre-weigh.</summary>
    public IReadOnlyList<string> Receivers
    {
        get => _receivers;
        private set => RaiseAndSetIfChanged(ref _receivers, value);
    }

    private string? _receivedBy;

    public string? ReceivedBy
    {
        get => _receivedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _receivedBy, value))
            {
                ReceiveCommand.Refresh();
            }
        }
    }

    private DateTime _receivedAt;

    public DateTime ReceivedAt
    {
        get => _receivedAt;
        set => RaiseAndSetIfChanged(ref _receivedAt, value);
    }

    private string _supplier = string.Empty;

    public string Supplier
    {
        get => _supplier;
        set
        {
            if (RaiseAndSetIfChanged(ref _supplier, value ?? string.Empty))
            {
                ReceiveCommand.Refresh();
            }
        }
    }

    private string _deliveryReference = string.Empty;

    public string DeliveryReference
    {
        get => _deliveryReference;
        set => RaiseAndSetIfChanged(ref _deliveryReference, value ?? string.Empty);
    }

    private string _notes = string.Empty;

    public string Notes
    {
        get => _notes;
        set => RaiseAndSetIfChanged(ref _notes, value ?? string.Empty);
    }

    private IReadOnlyList<ReceiptLineRow> _lines = [];

    public IReadOnlyList<ReceiptLineRow> Lines
    {
        get => _lines;
        private set
        {
            if (RaiseAndSetIfChanged(ref _lines, value))
            {
                ReceiveCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<StockMaterial> _materials = [];

    public IReadOnlyList<StockMaterial> Materials
    {
        get => _materials;
        private set => RaiseAndSetIfChanged(ref _materials, value);
    }

    private IReadOnlyList<StockReceipt> _receipts = [];

    /// <summary>The latest receiving records, newest first.</summary>
    public IReadOnlyList<StockReceipt> Receipts
    {
        get => _receipts;
        private set => RaiseAndSetIfChanged(ref _receipts, value);
    }

    private StockReceipt? _selectedReceipt;

    public StockReceipt? SelectedReceipt
    {
        get => _selectedReceipt;
        private set => RaiseAndSetIfChanged(ref _selectedReceipt, value);
    }

    private IReadOnlyList<PurchaseView> _toReceive = [];

    /// <summary>The purchases placed and not yet received in full, to receive a delivery against.</summary>
    public IReadOnlyList<PurchaseView> PurchasesToReceive
    {
        get => _toReceive;
        private set => RaiseAndSetIfChanged(ref _toReceive, value);
    }

    private PurchaseView? _against;

    /// <summary>
    /// The purchase the delivery is received against (step 8: checked against the purchase order): picking one fills in its
    /// supplier and a line for each material still to come, with its grams, for the lot, expiry and check to be added.
    /// </summary>
    public PurchaseView? Against
    {
        get => _against;
        set
        {
            if (!RaiseAndSetIfChanged(ref _against, value) || value is null)
            {
                return;
            }

            Supplier = value.Purchase.Supplier;
            var materials = Materials.ToDictionary(m => m.Id);
            Lines =
            [
                .. value.Purchase.Lines
                    .Where(l => value.ReceivedOf(l.RmsMaterialId) < l.Grams && materials.ContainsKey(l.RmsMaterialId))
                    .Select(l => new ReceiptLineRow(++_nextKey) { Material = materials[l.RmsMaterialId], Grams = l.Grams - value.ReceivedOf(l.RmsMaterialId) }),
            ];
        }
    }

    public static string PurchaseText(PurchaseView view) =>
        $"{view.Purchase.Number} · {view.Purchase.Supplier} · by {view.Purchase.NeededBy.ToString("ddd d MMM", CultureInfo.CurrentCulture)}";

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand AddLineCommand { get; }

    public ScreenCommand ReceiveCommand { get; }

    public void RemoveLine(ReceiptLineRow line) => Lines = [.. Lines.Where(l => l != line)];

    /// <summary>A receiving record picked from the list: its lines shown, or put away when picked again.</summary>
    public void PickReceipt(StockReceipt receipt) => SelectedReceipt = SelectedReceipt?.Id == receipt.Id ? null : receipt;

    public string LocationOf(StockReceipt receipt) => Locations.FirstOrDefault(l => l.Id == receipt.LocationId)?.Name ?? string.Empty;

    public static string AtText(DateTime at) => at.ToString("ddd d MMM yyyy, h:mm tt", CultureInfo.CurrentCulture);

    private void AddLine() => Lines = [.. Lines, new ReceiptLineRow(++_nextKey)];

    private async Task ReadAsync()
    {
        var locations = await _stock.GetLocationsAsync(CancellationToken.None);
        var materials = await _stock.GetMaterialsAsync(CancellationToken.None);
        var receipts = await _stock.GetReceiptsAsync(RecentCount, CancellationToken.None);
        var purchases = await _purchases.GetAllAsync(CancellationToken.None);
        _staffList = await _staff.GetAllAsync(CancellationToken.None);
        ApplyRefresh(() =>
        {
            Locations = [.. locations.Where(l => l.IsActive)];
            Materials = materials;
            Receipts = receipts;
            PurchasesToReceive = [.. purchases.Where(p => PurchaseRules.StepOf(p.Purchase) == PurchaseStep.Ordered && !p.IsReceived)];
            var keepAgainst = Against?.Purchase.Id;
            _against = PurchasesToReceive.FirstOrDefault(p => p.Purchase.Id == keepAgainst);
            RaisePropertyChanged(nameof(Against));
            var keep = Location?.Id;
            _location = null;
            Location = Locations.FirstOrDefault(l => l.Id == keep);
        });
    }

    private async Task ReceiveAsync()
    {
        var lines = Lines.Where(l => l.Material is not null || l.Grams > 0m || l.Lot.Trim().Length > 0).ToList();
        if (lines.FirstOrDefault(l => l.Material is null) is not null)
        {
            throw new BusinessRuleException("Pick the material of each line, or remove the line.");
        }

        if (lines.FirstOrDefault(l => l.Expiry is null) is { } noExpiry)
        {
            throw new BusinessRuleException($"Give {noExpiry.Material!.Name}'s expiry, as its label shows it.");
        }

        var number = await _stock.ReceiveAsync(
            new StockReceipt
            {
                ReceivedAt = ReceivedAt, LocationId = Location!.Id, Supplier = Supplier, DeliveryReference = DeliveryReference, ReceivedBy = ReceivedBy!, Notes = Notes,
                PurchaseId = Against?.Purchase.Id,
                Lines = [.. lines.Select(l => new StockReceiptLine
                {
                    RmsMaterialId = l.Material!.Id, MaterialName = l.Material.Name, Quantity = l.Grams, Lot = l.Lot, Expiry = l.Expiry!.Value,
                    TemperatureC = l.Temperature, IsAccepted = l.IsAccepted, RejectReason = l.RejectReason,
                })],
            },
            CancellationToken.None);
        var into = Location.Name;
        Supplier = string.Empty;
        DeliveryReference = string.Empty;
        Notes = string.Empty;
        _against = null;
        RaisePropertyChanged(nameof(Against));
        Lines = [];
        AddLine();
        ReceivedAt = _clock.GetLocalNow().DateTime;
        await ReadAsync();
        SelectedReceipt = Receipts.FirstOrDefault(r => r.Number == number);
        var rejected = lines.Count(l => !l.IsAccepted);
        SuccessMessage = $"{number} was received into {into}" + (rejected > 0 ? $", with {rejected} line{(rejected == 1 ? string.Empty : "s")} rejected." : ".");
    }
}
