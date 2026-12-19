using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → Stock and Purchasing: which of a place's fields a purchase order's Receive tab asks for (docs/adr/0049), and whether a posting may take stock below 0 (docs/adr/0022). What a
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

    private bool _receivesSublocation = true;

    /// <summary>The Receive tab's Sublocation column.</summary>
    public bool ReceivesSublocation { get => _receivesSublocation; set => RaiseAndSetIfChanged(ref _receivesSublocation, value); }

    private bool _receivesTemperature = true;

    /// <summary>The Receive tab's temperature (°C) column.</summary>
    public bool ReceivesTemperature { get => _receivesTemperature; set => RaiseAndSetIfChanged(ref _receivesTemperature, value); }

    private bool _allowsNegativeStock;

    /// <summary>A release, transfer, wastage, return, adjustment or count may take an item below 0 at its place (docs/adr/0022).</summary>
    public bool AllowsNegativeStock { get => _allowsNegativeStock; set => RaiseAndSetIfChanged(ref _allowsNegativeStock, value); }

    protected override object Fields =>
        (ReceivesSublocation, ReceivesTemperature, AllowsNegativeStock);

    protected override async Task ReadAsync()
    {
        var stored = await _editor.GetAsync(CancellationToken.None);
        (ReceivesSublocation, ReceivesTemperature) = (stored.Receiving.Sublocation, stored.Receiving.Temperature);
        AllowsNegativeStock = stored.AllowsNegativeStock;
    }

    protected override async Task WriteAsync()
    {
        var receiving = new ReceivingFields(ReceivesSublocation, ReceivesTemperature);
        await _editor.SaveAsync(new StoresSettingsDetail(receiving, AllowsNegativeStock), CancellationToken.None);
        SuccessMessage = "Stock and purchasing settings saved.";
    }
}
