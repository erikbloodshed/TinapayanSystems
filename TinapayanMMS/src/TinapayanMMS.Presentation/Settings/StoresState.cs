using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → Stock and Purchasing: how many days before its expiry a lot shows as near (docs/adr/0023), which of a lot's
/// fields a purchase order's Receive tab asks for, and whether a posting may take stock below 0 (docs/adr/0022). What a
/// purchase order is taxed at is Settings → Taxing Schemes' (docs/adr/0042).
/// </summary>
public sealed class StoresState : SettingsFormState
{
    private readonly IStoresSettingsEditor _editor;

    public StoresState(IStoresSettingsEditor editor, ILogger logger)
        : base(logger)
    {
        _editor = editor;
    }

    private decimal? _nearExpiryDays;

    public decimal? NearExpiryDays
    {
        get => _nearExpiryDays;
        set => RaiseAndSetIfChanged(ref _nearExpiryDays, value);
    }

    private bool _receivesLot = true;

    /// <summary>The Receive tab's Lot column.</summary>
    public bool ReceivesLot { get => _receivesLot; set => RaiseAndSetIfChanged(ref _receivesLot, value); }

    private bool _receivesExpiry = true;

    /// <summary>The Receive tab's Expiry column.</summary>
    public bool ReceivesExpiry { get => _receivesExpiry; set => RaiseAndSetIfChanged(ref _receivesExpiry, value); }

    private bool _receivesSublocation = true;

    /// <summary>The Receive tab's Sublocation column.</summary>
    public bool ReceivesSublocation { get => _receivesSublocation; set => RaiseAndSetIfChanged(ref _receivesSublocation, value); }

    private bool _receivesTemperature = true;

    /// <summary>The Receive tab's temperature (°C) column.</summary>
    public bool ReceivesTemperature { get => _receivesTemperature; set => RaiseAndSetIfChanged(ref _receivesTemperature, value); }

    private bool _allowsNegativeStock;

    /// <summary>A release, transfer, wastage, return, adjustment or count may take a lot below 0 at its place (docs/adr/0022).</summary>
    public bool AllowsNegativeStock { get => _allowsNegativeStock; set => RaiseAndSetIfChanged(ref _allowsNegativeStock, value); }

    protected override object Fields =>
        (NearExpiryDays, ReceivesLot, ReceivesExpiry, ReceivesSublocation, ReceivesTemperature, AllowsNegativeStock);

    protected override async Task ReadAsync()
    {
        var stored = await _editor.GetAsync(CancellationToken.None);
        NearExpiryDays = stored.NearExpiryDays;
        (ReceivesLot, ReceivesExpiry, ReceivesSublocation, ReceivesTemperature) =
            (stored.Receiving.Lot, stored.Receiving.Expiry, stored.Receiving.Sublocation, stored.Receiving.Temperature);
        AllowsNegativeStock = stored.AllowsNegativeStock;
    }

    protected override async Task WriteAsync()
    {
        var days = NearExpiryDays is { } typed && typed == decimal.Truncate(typed) && typed is >= 0 and <= 36500 ? (int)typed : -1;
        var receiving = new ReceivingFields(ReceivesLot, ReceivesExpiry, ReceivesSublocation, ReceivesTemperature);
        await _editor.SaveAsync(new StoresSettingsDetail(days, receiving, AllowsNegativeStock), CancellationToken.None);
        SuccessMessage = "Stock and purchasing settings saved.";
    }
}
