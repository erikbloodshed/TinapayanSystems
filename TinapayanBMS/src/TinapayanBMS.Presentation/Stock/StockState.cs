using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>
/// The Stock screen (SOP-PRD-001, section 5: the stock cards): the purchased ingredients with what primary storage and the
/// pre-weigh department hold of each, beside the picked one's lots, earliest expiry first, and its stock card at one
/// location; and a loss posted against a lot (section 7), initialled by QA.
/// </summary>
public sealed class StockState : ScreenState
{
    private readonly IStockRepository _stock;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;
    private IReadOnlyList<StockMaterialRow> _allRows = [];
    private IReadOnlyList<StaffMember> _staffList = [];

    public StockState(IStockRepository stock, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _stock = stock;
        _staff = staff;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        RecordLossCommand = new ScreenCommand(
            () => RunSafelyAsync(RecordLossAsync),
            () => LossLot is not null && LossGrams > 0m && LossReason.Trim().Length > 0 && LossBy is not null && LossConfirmedBy is not null);
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    private StockShowOption _show = StockShowOption.Options[0];

    public StockShowOption Show
    {
        get => _show;
        set
        {
            if (RaiseAndSetIfChanged(ref _show, value))
            {
                Filter();
            }
        }
    }

    private string _search = string.Empty;

    public string Search
    {
        get => _search;
        set
        {
            if (RaiseAndSetIfChanged(ref _search, value ?? string.Empty))
            {
                Filter();
            }
        }
    }

    private IReadOnlyList<StockMaterialRow> _rows = [];

    public IReadOnlyList<StockMaterialRow> Rows
    {
        get => _rows;
        private set => RaiseAndSetIfChanged(ref _rows, value);
    }

    private StockMaterialRow? _selected;

    public StockMaterialRow? Selected
    {
        get => _selected;
        private set => RaiseAndSetIfChanged(ref _selected, value);
    }

    private IReadOnlyList<StockLotRow> _lots = [];

    /// <summary>The picked material's lots at every location, earliest expiry first.</summary>
    public IReadOnlyList<StockLotRow> Lots
    {
        get => _lots;
        private set => RaiseAndSetIfChanged(ref _lots, value);
    }

    private IReadOnlyList<StockLocation> _locations = [];

    public IReadOnlyList<StockLocation> Locations
    {
        get => _locations;
        private set => RaiseAndSetIfChanged(ref _locations, value);
    }

    private StockLocation? _cardLocation;

    /// <summary>The location whose card is shown: where the material has stock, to start with, or pre-weigh.</summary>
    public StockLocation? CardLocation
    {
        get => _cardLocation;
        private set => RaiseAndSetIfChanged(ref _cardLocation, value);
    }

    private IReadOnlyList<StockCardLine> _card = [];

    public IReadOnlyList<StockCardLine> Card
    {
        get => _card;
        private set => RaiseAndSetIfChanged(ref _card, value);
    }

    // The loss strip.
    private StockLotRow? _lossLot;

    public StockLotRow? LossLot
    {
        get => _lossLot;
        set
        {
            if (RaiseAndSetIfChanged(ref _lossLot, value))
            {
                Custodians = value is null ? [] : StaffRules.Holding(_staffList, StockRules.CustodianOf(value.Lot.Store));
                LossBy = null;
                RecordLossCommand.Refresh();
            }
        }
    }

    private decimal _lossGrams;

    public decimal LossGrams
    {
        get => _lossGrams;
        set
        {
            if (RaiseAndSetIfChanged(ref _lossGrams, value))
            {
                RecordLossCommand.Refresh();
            }
        }
    }

    private string _lossReason = string.Empty;

    public string LossReason
    {
        get => _lossReason;
        set
        {
            if (RaiseAndSetIfChanged(ref _lossReason, value ?? string.Empty))
            {
                RecordLossCommand.Refresh();
            }
        }
    }

    private string? _lossBy;

    public string? LossBy
    {
        get => _lossBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _lossBy, value))
            {
                RecordLossCommand.Refresh();
            }
        }
    }

    private string? _lossConfirmedBy;

    public string? LossConfirmedBy
    {
        get => _lossConfirmedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _lossConfirmedBy, value))
            {
                RecordLossCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<string> _custodians = [];

    /// <summary>Who may post a loss of the picked lot: its store's custodians.</summary>
    public IReadOnlyList<string> Custodians
    {
        get => _custodians;
        private set => RaiseAndSetIfChanged(ref _custodians, value);
    }

    private IReadOnlyList<string> _qa = [];

    public IReadOnlyList<string> Qa
    {
        get => _qa;
        private set => RaiseAndSetIfChanged(ref _qa, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand RecordLossCommand { get; }

    /// <summary>The material at an address (stock/12), as the list's pick does; one with no stock shows under All materials.</summary>
    public Task OpenAsync(int materialId) => LoadSafelyAsync(async () =>
    {
        if (_allRows.Count == 0)
        {
            await ReadAsync();
        }

        if (_allRows.FirstOrDefault(r => r.Id == materialId) is not { } row)
        {
            return;
        }

        if (!row.HasStock && !Show.All)
        {
            Show = StockShowOption.Options[1];
        }

        await PickRowAsync(row, null);
    });

    public Task PickAsync(StockMaterialRow row) => LoadSafelyAsync(() => PickRowAsync(row, null));

    public Task ShowCardAtAsync(StockLocation location) => LoadSafelyAsync(async () =>
    {
        if (Selected is { } row)
        {
            await PickRowAsync(row, location.Id);
        }
    });

    private async Task ReadAsync()
    {
        var materials = await _stock.GetMaterialsAsync(CancellationToken.None);
        var lots = (await _stock.GetLotsAsync(CancellationToken.None)).ToLookup(l => l.MaterialId);
        var locations = await _stock.GetLocationsAsync(CancellationToken.None);
        _staffList = await _staff.GetAllAsync(CancellationToken.None);
        var today = Today;
        ApplyRefresh(() =>
        {
            _allRows = [.. materials.Select(m => new StockMaterialRow(m, [.. lots[m.Id]], today))];
            Locations = locations;
            Qa = StaffRules.Holding(_staffList, StaffRoles.QualityAssurance);
            Filter();
        });

        if (Selected is { } picked && _allRows.FirstOrDefault(r => r.Id == picked.Id) is { } again)
        {
            await PickRowAsync(again, CardLocation?.Id);
        }
    }

    private async Task PickRowAsync(StockMaterialRow row, int? locationId)
    {
        var today = Today;
        var location = Locations.FirstOrDefault(l => l.Id == locationId)
            ?? Locations.FirstOrDefault(l => row.Lots.Any(lot => lot.LocationId == l.Id))
            ?? Locations.FirstOrDefault(l => l.Id == StockLocation.PreWeighId)
            ?? (Locations.Count > 0 ? Locations[0] : null);
        var card = location is null ? [] : await _stock.GetCardAsync(row.Id, location.Id, CancellationToken.None);
        Selected = row;
        Lots = [.. row.Lots.Select(l => new StockLotRow(l, StockRules.UrgencyOf(l.Expiry, today)))];
        CardLocation = location;
        Card = StockCardLine.Of(card);
        if (LossLot is not null && !Lots.Any(l => l.Key == LossLot.Key && l.Lot.MaterialId == LossLot.Lot.MaterialId))
        {
            LossLot = null;
        }
    }

    private void Filter()
    {
        var search = Search.Trim();
        Rows =
        [
            .. _allRows.Where(r => (Show.All || r.HasStock)
                && (search.Length == 0 || r.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) || r.Category.Contains(search, StringComparison.CurrentCultureIgnoreCase))),
        ];
    }

    private async Task RecordLossAsync()
    {
        var lot = LossLot!.Lot;
        var grams = LossGrams;
        await _stock.RecordLossAsync(
            new StockLoss(lot.LocationId, lot.MaterialId, lot.Lot, lot.Expiry, grams, LossReason, LossBy!, LossConfirmedBy!),
            _clock.GetLocalNow().DateTime,
            CancellationToken.None);
        LossGrams = 0m;
        LossReason = string.Empty;
        LossLot = null;
        await ReadAsync();
        SuccessMessage = $"The loss of {StockRules.Grams(grams)} of {lot.MaterialName}, lot {lot.Lot}, was posted to {lot.LocationName}'s card.";
    }
}
