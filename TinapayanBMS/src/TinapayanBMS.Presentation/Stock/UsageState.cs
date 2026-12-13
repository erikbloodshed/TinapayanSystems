using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>A Batch Sheet with kit lines recorded and not yet taken off pre-weigh's cards.</summary>
public sealed record UsageSheet(int SheetId, string Number, IReadOnlyList<UsageLine> Lines)
{
    public static string LotText(UsageLine line) =>
        line.Lot is { Length: > 0 } lot ? lot + (line.Expiry is { } e ? " · " + e.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : string.Empty) : "No lot recorded";

    public static string GramsText(UsageLine line) => line.Grams.ToString("#,0.#", CultureInfo.CurrentCulture);
}

/// <summary>
/// Stock → Usage (SOP-PRD-001, step 14): what each Batch Sheet's recorded kits used, by lot, for a Storekeeper to post to
/// pre-weigh's stock cards the same day; what remains on the cards is the excess, kept for later batches.
/// </summary>
public sealed class UsageState : ScreenState
{
    private readonly IStockRepository _stock;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;

    public UsageState(IStockRepository stock, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _stock = stock;
        _staff = staff;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
    }

    private IReadOnlyList<UsageSheet> _sheets = [];

    public IReadOnlyList<UsageSheet> Sheets
    {
        get => _sheets;
        private set => RaiseAndSetIfChanged(ref _sheets, value);
    }

    private string? _postedBy;

    public string? PostedBy
    {
        get => _postedBy;
        set => RaiseAndSetIfChanged(ref _postedBy, value);
    }

    private IReadOnlyList<string> _storekeepers = [];

    public IReadOnlyList<string> Storekeepers
    {
        get => _storekeepers;
        private set => RaiseAndSetIfChanged(ref _storekeepers, value);
    }

    public ScreenCommand LoadCommand { get; }

    /// <summary>Posts one sheet's lines to pre-weigh's cards, signed by the Storekeeper picked.</summary>
    public Task PostAsync(UsageSheet sheet) => RunSafelyAsync(async () =>
    {
        if (PostedBy is null)
        {
            throw new BusinessRuleException("Pick the Storekeeper who posts it.");
        }

        await _stock.PostUsageAsync(sheet.SheetId, PostedBy, _clock.GetLocalNow().DateTime, CancellationToken.None);
        await ReadAsync();
        SuccessMessage = $"{sheet.Number}'s use was posted to pre-weigh's stock cards.";
    });

    private async Task ReadAsync()
    {
        var lines = await _stock.GetUsageToPostAsync(CancellationToken.None);
        var staff = await _staff.GetAllAsync(CancellationToken.None);
        ApplyRefresh(() =>
        {
            Sheets = [.. lines.GroupBy(l => (l.SheetId, l.SheetNumber)).Select(g => new UsageSheet(g.Key.SheetId, g.Key.SheetNumber, [.. g]))];
            Storekeepers = StaffRules.Holding(staff, StockRules.CustodianOf(StockStore.PreWeigh));
        });
    }
}
