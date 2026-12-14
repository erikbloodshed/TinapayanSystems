using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.UseCases.Mms;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' TinapayanMMS page: where TinapayanMMS's server is from this PC, and the key its price list is read with. Save and Test saves them for this
/// Windows user and asks MMS Server at once. The first time, and whenever its certificate has changed, its fingerprint is
/// shown to be compared with the one on the server's own Settings, and accepted before anything is asked of it.
/// </summary>
public sealed class MmsServerState : SettingsFormState
{
    private readonly IViewStateStore _viewState;
    private readonly IMmsPrices _mms;

    public MmsServerState(IViewStateStore viewState, IMmsPrices mms, ILogger logger)
        : base(logger)
    {
        _viewState = viewState;
        _mms = mms;
        TrustCommand = new ScreenCommand(() => RunSafelyAsync(TrustAsync), () => Shown is not null);
    }

    private string _address = string.Empty;

    /// <summary>MMS Server's address, as https://office-pc:5292; empty when this PC isn't connected to it.</summary>
    public string Address { get => _address; set => RaiseAndSetIfChanged(ref _address, value ?? string.Empty); }

    private string _key = string.Empty;

    public string Key { get => _key; set => RaiseAndSetIfChanged(ref _key, value ?? string.Empty); }

    private UntrustedMmsException? _shown;

    /// <summary>The certificate it showed, waiting to be accepted; null while there's none to accept.</summary>
    public UntrustedMmsException? Shown
    {
        get => _shown;
        private set
        {
            RaiseAndSetIfChanged(ref _shown, value);
            TrustCommand.Refresh();
        }
    }

    /// <summary>Accepts the certificate shown, then asks again.</summary>
    public ScreenCommand TrustCommand { get; }

    protected override object Fields => (Address, Key);

    // Nothing changed is still worth asking of the server again.
    protected override bool CanSave => true;

    protected override Task ReadAsync()
    {
        var saved = MmsSettings.ReadFrom(_viewState);
        (Address, Key, Shown) = (saved.Address ?? string.Empty, saved.Key ?? string.Empty, null);
        return Task.CompletedTask;
    }

    protected override async Task WriteAsync()
    {
        var before = MmsSettings.ReadFrom(_viewState);
        var address = string.IsNullOrWhiteSpace(Address) ? null : Address.Trim();

        // Another address is another server: the certificate accepted for the last one says nothing of it.
        var fingerprint = string.Equals(before.Address, address, StringComparison.OrdinalIgnoreCase) ? before.Fingerprint : null;
        new MmsSettings(address, string.IsNullOrWhiteSpace(Key) ? null : Key.Trim(), fingerprint).WriteTo(_viewState);
        (Address, Shown) = (address ?? string.Empty, null);
        MarkSaved();
        if (address is null)
        {
            SuccessMessage = "Saved. This PC isn't connected to TinapayanMMS, and nothing of it shows.";
            return;
        }

        await TestAsync();
    }

    private async Task TrustAsync()
    {
        (MmsSettings.ReadFrom(_viewState) with { Fingerprint = Shown!.Fingerprint }).WriteTo(_viewState);
        Shown = null;
        await TestAsync();
    }

    private async Task TestAsync()
    {
        try
        {
            var status = await _mms.GetStatusAsync(CancellationToken.None);
            SuccessMessage = $"Saved. {status.Name} {status.Version} answered. Match its items in Raw Materials, on a material's Purchase Cost Setup.";
        }
        catch (UntrustedMmsException untrusted)
        {
            Shown = untrusted;
        }
        catch (MmsUnavailableException ex)
        {
            throw new MmsUnavailableException($"Saved. {ex.Message}", ex);
        }
    }
}
