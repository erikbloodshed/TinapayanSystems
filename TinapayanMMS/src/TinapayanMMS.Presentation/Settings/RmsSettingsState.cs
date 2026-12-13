using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Rms;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>Settings → TinapayanRMS, an administrator's (docs/adr/0020): where its Recipe API is, and its key.</summary>
public sealed class RmsSettingsState : ScreenState
{
    private readonly IRmsSettingsEditor _editor;

    public RmsSettingsState(IRmsSettingsEditor editor, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync));
        TestCommand = new ScreenCommand(() => RunSafelyAsync(async () => SuccessMessage = (await _editor.TestAsync(CancellationToken.None)).Text));
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand TestCommand { get; }

    private string _address = string.Empty;

    public string Address { get => _address; set => RaiseAndSetIfChanged(ref _address, value ?? string.Empty); }

    private string _newKey = string.Empty;

    /// <summary>A key typed to replace the one kept; empty keeps it.</summary>
    public string NewKey { get => _newKey; set => RaiseAndSetIfChanged(ref _newKey, value ?? string.Empty); }

    private bool _hasKey;

    public bool HasKey { get => _hasKey; private set => RaiseAndSetIfChanged(ref _hasKey, value); }

    private async Task LoadAsync()
    {
        var stored = await _editor.GetAsync(CancellationToken.None);
        (Address, HasKey, NewKey) = (stored.Address, stored.HasKey, string.Empty);
    }

    private async Task SaveAsync()
    {
        await _editor.SaveAsync(new RmsSettingsSave(Address, NewKey.Length == 0 ? null : NewKey), CancellationToken.None);
        await LoadAsync();
        SuccessMessage = "TinapayanRMS's settings saved.";
    }
}
