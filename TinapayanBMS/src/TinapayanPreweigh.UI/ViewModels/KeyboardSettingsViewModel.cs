using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// The Settings dialog's Keyboard card: whether the Vim keys are on. Kept for the Windows user on this PC, in
/// settings.json (ISettingsStore), not in the database: it's how one person likes to work, not the bakeshop's data. As
/// TinapayanRMS's Keyboard tab.
/// </summary>
public sealed class KeyboardSettingsViewModel : ReactiveObject
{
    private readonly ISettingsStore _settings;
    private readonly Action<bool> _applyVimKeys;
    private bool _isVimKeysOn;

    /// <param name="settings">Where the setting is kept.</param>
    /// <param name="applyVimKeys">Turns the keys on or off in the running app as the box is ticked or cleared.</param>
    public KeyboardSettingsViewModel(ISettingsStore settings, Action<bool> applyVimKeys)
    {
        _settings = settings;
        _applyVimKeys = applyVimKeys;
        _isVimKeysOn = settings.LoadVimKeys();
    }

    public bool IsVimKeysOn
    {
        get => _isVimKeysOn;
        set
        {
            if (_isVimKeysOn == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _isVimKeysOn, value);
            _settings.SaveVimKeys(value);
            _applyVimKeys(value);
        }
    }
}
