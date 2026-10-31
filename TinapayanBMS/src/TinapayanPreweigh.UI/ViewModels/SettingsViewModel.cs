using System.Globalization;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using ILogger = Serilog.ILogger;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// The Settings dialog: where TinapayanRMS's Recipe API is, and its key. Save and Test saves them for this PC and asks RMS
/// at once whether it answers, so a wrong address shows straight away rather than on the next screen that reads a recipe.
/// </summary>
public sealed class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsStore _settings;
    private readonly IRmsRecipeSource _rms;

    public SettingsViewModel(ISettingsStore settings, IRmsRecipeSource rms, ILogger logger)
        : base(logger)
    {
        _settings = settings;
        _rms = rms;
        LoadCommand = ReactiveCommand.Create(Load);
        SaveAndTestCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(SaveAndTestAsync));
    }

    private string _address = RmsSettings.DefaultAddress;
    /// <summary>The Recipe API's address: http://localhost:5290 on the RMS PC, otherwise that PC's name or address.</summary>
    public string Address
    {
        get => _address;
        set => this.RaiseAndSetIfChanged(ref _address, value);
    }

    private string _key = string.Empty;
    /// <summary>The Recipe API's key, when its recipeapi.json sets one; empty when it doesn't.</summary>
    public string Key
    {
        get => _key;
        set => this.RaiseAndSetIfChanged(ref _key, value);
    }

    /// <summary>Puts the saved settings in the form: every time the dialog opens, so it never shows a half-typed old one.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> SaveAndTestCommand { get; }

    private void Load()
    {
        var saved = _settings.LoadRms();
        Address = saved.Address;
        Key = saved.Key ?? string.Empty;
        ErrorMessage = null;
        SuccessMessage = null;
    }

    private async Task SaveAndTestAsync()
    {
        var address = string.IsNullOrWhiteSpace(Address) ? RmsSettings.DefaultAddress : Address.Trim();
        _settings.SaveRms(new RmsSettings(address, string.IsNullOrWhiteSpace(Key) ? null : Key.Trim()));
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

        SuccessMessage = string.Create(CultureInfo.CurrentCulture, $"Saved. {status.App} answered at {address} (Recipe API version {status.ApiVersion}).");
    }
}
