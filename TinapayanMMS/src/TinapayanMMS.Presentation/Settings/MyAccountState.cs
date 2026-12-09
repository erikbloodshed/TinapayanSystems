using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → My Account: who is signed in, their own password (docs/adr/0004), and their own default location, where their
/// new forms start ahead of the shop's default.
/// </summary>
public sealed class MyAccountState : ScreenState
{
    private readonly IMyAccount _account;
    private readonly ILocationEditor _locations;
    private readonly CurrentUserState _current;

    public MyAccountState(IMyAccount account, ILocationEditor locations, CurrentUserState current, ILogger logger)
        : base(logger)
    {
        _account = account;
        _locations = locations;
        _current = current;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadLocationsAsync));
        ChangePasswordCommand = new ScreenCommand(() => RunSafelyAsync(ChangePasswordAsync));
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand ChangePasswordCommand { get; }

    private IReadOnlyList<LocationDetail> _allLocations = [];

    /// <summary>The active locations, to pick a default from.</summary>
    public IReadOnlyList<LocationDetail> Locations => [.. _allLocations.Where(l => l.IsActive)];

    /// <summary>The shop's default location, which the user's forms start at while they have none of their own.</summary>
    public string ShopDefaultName => _allLocations.FirstOrDefault(l => l.IsDefault)?.Name ?? string.Empty;

    /// <summary>The user's own default location; null for the shop's default.</summary>
    public LocationDetail? DefaultLocation => _allLocations.FirstOrDefault(l => l.IsActive && l.Id == _current.User?.DefaultLocationId);

    /// <summary>Saves <paramref name="location"/> as the user's own default (null for the shop's), and signs them in with it.</summary>
    public Task SetDefaultLocationAsync(LocationDetail? location) => RunSafelyAsync(async () =>
    {
        var user = await _account.SetDefaultLocationAsync(new DefaultLocationChange(location?.Id), CancellationToken.None);
        _current.Set(user);
        RaisePropertyChanged(nameof(DefaultLocation));
        SuccessMessage = location is null
            ? $"Your new forms start at the shop's default location, {ShopDefaultName}."
            : $"Your new forms start at {location.Name}.";
    });

    private async Task LoadLocationsAsync()
    {
        _allLocations = await _locations.GetAllAsync(CancellationToken.None);
        RaisePropertyChanged(nameof(Locations));
        RaisePropertyChanged(nameof(DefaultLocation));
        RaisePropertyChanged(nameof(ShopDefaultName));
    }

    public string UserName => _current.User?.UserName ?? string.Empty;

    public string FullName => _current.User?.FullName ?? string.Empty;

    public bool IsAdministrator => _current.IsAdministrator;

    private string _currentPassword = string.Empty;

    public string CurrentPassword
    {
        get => _currentPassword;
        set => RaiseAndSetIfChanged(ref _currentPassword, value ?? string.Empty);
    }

    private string _newPassword = string.Empty;

    public string NewPassword
    {
        get => _newPassword;
        set => RaiseAndSetIfChanged(ref _newPassword, value ?? string.Empty);
    }

    private string _confirmation = string.Empty;

    public string Confirmation
    {
        get => _confirmation;
        set => RaiseAndSetIfChanged(ref _confirmation, value ?? string.Empty);
    }

    private async Task ChangePasswordAsync()
    {
        try
        {
            PasswordRules.EnsureMatches(NewPassword, Confirmation);
            await _account.ChangePasswordAsync(new PasswordChange(CurrentPassword, NewPassword), CancellationToken.None);
            SuccessMessage = "Your password is changed. Use the new one from now on.";
        }
        finally
        {
            CurrentPassword = string.Empty;
            NewPassword = string.Empty;
            Confirmation = string.Empty;
        }
    }
}
