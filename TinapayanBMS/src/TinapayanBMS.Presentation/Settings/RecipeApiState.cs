using System.Globalization;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Settings;

/// <summary>
/// Settings' Recipe API tab: where TinapayanRMS's Recipe API is from this PC, and its key. Save and Test saves them for
/// this Windows user and asks RMS at once whether it answers, so a wrong address shows straight away rather than on the
/// next sync; then it syncs quietly, as closing the WPF app's Settings dialog did, since the address may be new. The WPF
/// app's SettingsViewModel, as a plain class.
/// </summary>
public sealed class RecipeApiState : ScreenState
{
    private readonly IViewStateStore _viewState;
    private readonly IRmsRecipeSource _rms;
    private readonly SyncState _sync;

    public RecipeApiState(IViewStateStore viewState, IRmsRecipeSource rms, SyncState sync, ILogger logger)
        : base(logger)
    {
        _viewState = viewState;
        _rms = rms;
        _sync = sync;
        LoadCommand = ScreenCommand.Of(Load);
        SaveAndTestCommand = new ScreenCommand(() => RunSafelyAsync(SaveAndTestAsync));
    }

    private string _address = RmsSettings.DefaultAddress;
    /// <summary>The Recipe API's address: http://localhost:5290 on the RMS PC, otherwise that PC's name or address.</summary>
    public string Address
    {
        get => _address;
        set => RaiseAndSetIfChanged(ref _address, value);
    }

    private string _key = string.Empty;
    /// <summary>The Recipe API's key, when its recipeapi.json sets one; empty when it doesn't.</summary>
    public string Key
    {
        get => _key;
        set => RaiseAndSetIfChanged(ref _key, value);
    }

    /// <summary>Puts the saved settings in the form, each time the tab opens, so it never shows a half-typed old one.</summary>
    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveAndTestCommand { get; }

    private void Load()
    {
        var saved = RmsSettings.ReadFrom(_viewState);
        Address = saved.Address;
        Key = saved.Key ?? string.Empty;
    }

    private async Task SaveAndTestAsync()
    {
        var address = string.IsNullOrWhiteSpace(Address) ? RmsSettings.DefaultAddress : Address.Trim();
        new RmsSettings(address, string.IsNullOrWhiteSpace(Key) ? null : Key.Trim()).WriteTo(_viewState);
        Address = address;

        RmsStatus status;
        try
        {
            status = await _rms.GetStatusAsync(CancellationToken.None);
        }
        catch (RmsUnavailableException ex)
        {
            throw new RmsUnavailableException($"Saved. {ex.Message}", ex);
        }
        finally
        {
            // The address may be new: the copy is brought up to date from it, saying nothing unless that fails. Counted
            // as this screen's work, so a test waits for it; SyncState says itself what went wrong.
            _ = Work.RunAsync(_sync.SyncQuietlyAsync);
        }

        SuccessMessage = string.Create(CultureInfo.CurrentCulture, $"Saved. {status.App} answered at {address} (Recipe API version {status.ApiVersion}).");
    }
}
