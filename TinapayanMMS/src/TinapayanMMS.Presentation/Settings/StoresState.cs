using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → Stores: how many days before its expiry a lot shows as near (docs/adr/0023), and the VAT rate a purchase
/// order's taxed lines are charged (docs/adr/0027).
/// </summary>
public sealed class StoresState : ScreenState
{
    private readonly IStoresSettingsEditor _editor;

    private StoresSettingsDetail? _stored;

    public StoresState(IStoresSettingsEditor editor, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => HasEdits);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveCommand { get; }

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

    public bool HasEdits => _stored is { } stored && (NearExpiryDays != stored.NearExpiryDays || TaxRate != stored.TaxRate);

    private async Task LoadAsync()
    {
        var keepTyped = HasEdits;
        _stored = await _editor.GetAsync(CancellationToken.None);
        if (!keepTyped)
        {
            NearExpiryDays = _stored.NearExpiryDays;
            TaxRate = _stored.TaxRate;
        }
    }

    private async Task SaveAsync()
    {
        var days = NearExpiryDays is { } typed && typed == decimal.Truncate(typed) && typed is >= 0 and <= 36500 ? (int)typed : -1;
        await _editor.SaveAsync(new StoresSettingsDetail(days, TaxRate ?? -1m), CancellationToken.None);
        _stored = null;
        await LoadAsync();
        SuccessMessage = "Stores settings saved.";
    }
}
