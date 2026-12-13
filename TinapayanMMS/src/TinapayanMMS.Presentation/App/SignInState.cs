using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.App;

/// <summary>What the sign-in panel is asking for.</summary>
public enum SignInStep
{
    /// <summary>Asking the server where it stands.</summary>
    Opening,

    /// <summary>The server can't be reached: Try Again.</summary>
    Unreachable,

    /// <summary>The server's certificate isn't the one this PC trusts: an administrator compares its fingerprint.</summary>
    TrustServer,

    /// <summary>An empty server: its first administrator's account.</summary>
    FirstAdministrator,

    /// <summary>A user name and password.</summary>
    SignIn,

    /// <summary>The window locked over a user's work: their password again.</summary>
    Unlock,
}

/// <summary>
/// The sign-in panel's state (docs/adr/0004, docs/plan/maui-app.md): what MMS Server says it needs, the boxes typed into,
/// and signing in, which unlocks the window (AppLock) for the user it signs in (CurrentUserState). Locked over someone's
/// work, it asks for their password again, or another user signs in in their place.
/// </summary>
public sealed class SignInState : ScreenState
{
    private readonly ISignIn _signIn;
    private readonly IMyAccount _account;
    private readonly AppLock _appLock;
    private readonly CurrentUserState _current;
    private readonly IServerLink _server;

    public SignInState(ISignIn signIn, IMyAccount account, AppLock appLock, CurrentUserState current, IServerLink server, ILogger logger)
        : base(logger)
    {
        _signIn = signIn;
        _account = account;
        _appLock = appLock;
        _current = current;
        _server = server;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(OpenAsync));
        SignInCommand = new ScreenCommand(() => RunSafelyAsync(SignInAsync));
        CreateAdministratorCommand = new ScreenCommand(() => RunSafelyAsync(CreateAdministratorAsync));
        TrustCommand = new ScreenCommand(() => RunSafelyAsync(TrustAsync));
        SwitchUserCommand = new ScreenCommand(() => RunSafelyAsync(SwitchUserAsync));
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SignInCommand { get; }

    public ScreenCommand CreateAdministratorCommand { get; }

    public ScreenCommand TrustCommand { get; }

    /// <summary>From a locked window: signs its user out, for another to sign in.</summary>
    public ScreenCommand SwitchUserCommand { get; }

    public string ServerName => _server.ServerName;

    private SignInStep _step;

    public SignInStep Step
    {
        get => _step;
        private set => RaiseAndSetIfChanged(ref _step, value);
    }

    private string _fingerprint = string.Empty;

    /// <summary>The fingerprint the server showed, for an administrator to compare (TrustServer).</summary>
    public string Fingerprint
    {
        get => _fingerprint;
        private set => RaiseAndSetIfChanged(ref _fingerprint, value);
    }

    private bool _certificateChanged;

    /// <summary>Whether this PC trusted another certificate: a changed server, not a first meeting.</summary>
    public bool CertificateChanged
    {
        get => _certificateChanged;
        private set => RaiseAndSetIfChanged(ref _certificateChanged, value);
    }

    private string _userName = string.Empty;

    public string UserName
    {
        get => _userName;
        set => RaiseAndSetIfChanged(ref _userName, value ?? string.Empty);
    }

    private string _fullName = string.Empty;

    public string FullName
    {
        get => _fullName;
        set => RaiseAndSetIfChanged(ref _fullName, value ?? string.Empty);
    }

    private string _password = string.Empty;

    public string Password
    {
        get => _password;
        set => RaiseAndSetIfChanged(ref _password, value ?? string.Empty);
    }

    private string _confirmation = string.Empty;

    public string Confirmation
    {
        get => _confirmation;
        set => RaiseAndSetIfChanged(ref _confirmation, value ?? string.Empty);
    }

    /// <summary>The PC's name, as the server lists its sessions by it.</summary>
    public static string PcName => Environment.MachineName;

    private async Task OpenAsync()
    {
        Step = SignInStep.Opening;
        ClearTyped();
        try
        {
            var status = await _signIn.GetStatusAsync(CancellationToken.None);
            if (status.NeedsFirstAdministrator)
            {
                Step = SignInStep.FirstAdministrator;
            }
            else if (_current.User is { } user && _appLock.HasSignedIn)
            {
                UserName = user.UserName;
                Step = SignInStep.Unlock;
            }
            else
            {
                Step = SignInStep.SignIn;
            }
        }
        catch (UntrustedServerException untrusted)
        {
            Fingerprint = untrusted.Fingerprint;
            CertificateChanged = untrusted.WasPinned;
            Step = SignInStep.TrustServer;
        }
        catch (ServerUnreachableException unreachable)
        {
            ErrorMessage = unreachable.Message;
            Step = SignInStep.Unreachable;
        }
    }

    private async Task SignInAsync()
    {
        try
        {
            var signedIn = await _signIn.SignInAsync(new SignInRequest(UserName, Password, PcName), CancellationToken.None);
            Unlock(signedIn);
        }
        finally
        {
            Password = string.Empty;
        }
    }

    private async Task CreateAdministratorAsync()
    {
        try
        {
            PasswordRules.EnsureMatches(Password, Confirmation);
            var signedIn = await _signIn.CreateFirstAdministratorAsync(new FirstAdministratorRequest(UserName, FullName, Password, PcName), CancellationToken.None);
            Unlock(signedIn);
        }
        finally
        {
            Password = string.Empty;
            Confirmation = string.Empty;
        }
    }

    private Task TrustAsync()
    {
        _server.Trust(Fingerprint);
        return OpenAsync();
    }

    private async Task SwitchUserAsync()
    {
        try
        {
            await _account.SignOutAsync(CancellationToken.None);
        }
        catch (NotSignedInException)
        {
            // Ended already: nothing to sign out of.
        }

        _current.Set(null);
        ClearTyped();
        Step = SignInStep.SignIn;
    }

    private void Unlock(SignedIn signedIn)
    {
        var switched = _current.User is { } previous && previous.Id != signedIn.User.Id;
        _current.Set(signedIn.User);
        _appLock.SetAutoLockMinutes(signedIn.AutoLockMinutes);
        ClearTyped();
        _appLock.Unlock();
        if (switched)
        {
            SwitchedUser?.Invoke();
        }
    }

    /// <summary>Raised when someone other than who was signed in signs in: the window starts afresh for them.</summary>
    public event Action? SwitchedUser;

    private void ClearTyped()
    {
        Password = string.Empty;
        Confirmation = string.Empty;
        ErrorMessage = null;
    }
}
