using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>Settings → Master Reset, an administrator's alone (docs/adr/0028): MMS put back as it was the day it was installed.</summary>
public sealed class MasterResetState : ScreenState
{
    private readonly IMasterReset _reset;
    private readonly ResetAnnouncer _announcer;

    public MasterResetState(IMasterReset reset, ResetAnnouncer announcer, ILogger logger)
        : base(logger)
    {
        _reset = reset;
        _announcer = announcer;
        ResetCommand = new ScreenCommand(() => RunSafelyAsync(ResetAsync));
    }

    /// <summary>The master reset; it runs once at a time, and the window loads afresh once it's done (ResetAnnouncer).</summary>
    public ScreenCommand ResetCommand { get; }

    private string _resetWord = string.Empty;

    /// <summary>The word typed to say a master reset is meant: RESET.</summary>
    public string ResetWord
    {
        get => _resetWord;
        set => RaiseAndSetIfChanged(ref _resetWord, value ?? string.Empty);
    }

    private string _resetPassword = string.Empty;

    /// <summary>The administrator's own password, asked again for a master reset; cleared after each try.</summary>
    public string ResetPassword
    {
        get => _resetPassword;
        set => RaiseAndSetIfChanged(ref _resetPassword, value ?? string.Empty);
    }

    /// <summary>Empties both boxes, as the page is left.</summary>
    public void ForgetTyped() => (ResetWord, ResetPassword) = (string.Empty, string.Empty);

    private async Task ResetAsync()
    {
        string file;
        try
        {
            file = await _reset.ResetAsync(new MasterResetRequest(ResetPassword, ResetWord), CancellationToken.None);
        }
        finally
        {
            ResetPassword = string.Empty;
        }

        ResetWord = string.Empty;
        _announcer.Announce($"MMS is reset: everything is as on the day it was installed, but your account. How it was before is backed up on the server's PC, as {file}.");
    }
}
