using System.Globalization;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Sms;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Settings;

/// <summary>
/// Settings' Sales Order API tab: where TinapayanSMS's Sales Order API is from this PC, and its key, as the Recipe API tab
/// is for TinapayanRMS. Save and Test saves them for this Windows user and asks SMS at once whether it answers, then syncs
/// quietly, which takes its sales orders into the Order Register. An empty address turns the link off.
/// </summary>
public sealed class SalesOrderApiState : ScreenState
{
    private readonly IViewStateStore _viewState;
    private readonly ISmsOrderSource _sms;
    private readonly SyncState _sync;

    public SalesOrderApiState(IViewStateStore viewState, ISmsOrderSource sms, SyncState sync, ILogger logger)
        : base(logger)
    {
        _viewState = viewState;
        _sms = sms;
        _sync = sync;
        LoadCommand = ScreenCommand.Of(Load);
        SaveAndTestCommand = new ScreenCommand(() => RunSafelyAsync(SaveAndTestAsync));
    }

    private string _address = string.Empty;
    /// <summary>The Sales Order API's address, as http://sms-pc:5291; empty when sales orders aren't taken from SMS.</summary>
    public string Address
    {
        get => _address;
        set => RaiseAndSetIfChanged(ref _address, value);
    }

    private string _key = string.Empty;
    /// <summary>The Sales Order API's key, the one in its salesorderapi.json; empty when it sets none.</summary>
    public string Key
    {
        get => _key;
        set => RaiseAndSetIfChanged(ref _key, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveAndTestCommand { get; }

    private void Load()
    {
        var saved = SmsSettings.ReadFrom(_viewState);
        Address = saved.Address ?? string.Empty;
        Key = saved.Key ?? string.Empty;
    }

    private async Task SaveAndTestAsync()
    {
        var address = string.IsNullOrWhiteSpace(Address) ? null : Address.Trim();
        new SmsSettings(address, string.IsNullOrWhiteSpace(Key) ? null : Key.Trim()).WriteTo(_viewState);
        Address = address ?? string.Empty;
        if (address is null)
        {
            SuccessMessage = "Saved. Sales orders aren't taken from TinapayanSMS on this PC.";
            return;
        }

        SmsStatus status;
        try
        {
            status = await _sms.GetStatusAsync(CancellationToken.None);
        }
        catch (SmsUnavailableException ex)
        {
            throw new SmsUnavailableException($"Saved. {ex.Message}", ex);
        }

        // Its orders come at once, saying nothing unless something needs a look. Counted as this screen's work, so a
        // test waits for it.
        _ = Work.RunAsync(_sync.SyncQuietlyAsync);
        SuccessMessage = string.Create(CultureInfo.CurrentCulture, $"Saved. {status.App} answered at {address} (Sales Order API version {status.Version}).");
    }
}
