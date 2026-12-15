using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → Stock and Purchasing: how many days before its expiry a lot shows as near (docs/adr/0023). What a purchase order
/// is taxed at is Settings → Taxing Schemes' (docs/adr/0042).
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

    protected override object Fields => ValueTuple.Create(NearExpiryDays);

    protected override async Task ReadAsync()
    {
        var stored = await _editor.GetAsync(CancellationToken.None);
        NearExpiryDays = stored.NearExpiryDays;
    }

    protected override async Task WriteAsync()
    {
        var days = NearExpiryDays is { } typed && typed == decimal.Truncate(typed) && typed is >= 0 and <= 36500 ? (int)typed : -1;
        await _editor.SaveAsync(new StoresSettingsDetail(days), CancellationToken.None);
        SuccessMessage = "Stock and purchasing settings saved.";
    }
}
