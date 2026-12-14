using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → Stock and Purchasing: how many days before its expiry a lot shows as near (docs/adr/0023), and the VAT rate a purchase
/// order's taxed lines are charged (docs/adr/0027).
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

    private decimal? _taxRate;

    /// <summary>The VAT rate, a percentage.</summary>
    public decimal? TaxRate
    {
        get => _taxRate;
        set => RaiseAndSetIfChanged(ref _taxRate, value);
    }

    protected override object Fields => (NearExpiryDays, TaxRate);

    protected override async Task ReadAsync()
    {
        var stored = await _editor.GetAsync(CancellationToken.None);
        (NearExpiryDays, TaxRate) = (stored.NearExpiryDays, stored.TaxRate);
    }

    protected override async Task WriteAsync()
    {
        var days = NearExpiryDays is { } typed && typed == decimal.Truncate(typed) && typed is >= 0 and <= 36500 ? (int)typed : -1;
        await _editor.SaveAsync(new StoresSettingsDetail(days, TaxRate ?? -1m), CancellationToken.None);
        SuccessMessage = "Stock and purchasing settings saved.";
    }
}
