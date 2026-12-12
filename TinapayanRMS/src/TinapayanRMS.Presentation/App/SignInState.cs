using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using ILogger = Serilog.ILogger;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Access;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.Presentation.App;

/// <summary>
/// The sign-in panel the locked window shows (AppLock). With a password set it asks for it; with none yet (a new
/// database, or one cleared by scripts/Reset-Password.ps1) it asks for a new one, twice, and that sets it. Either way the
/// window then unlocks, with the auto-lock's minutes read from the database. What's typed is cleared after every try,
/// and a database that can't be reached says so in the panel, where a Try Again reads it again. Before it reads anything,
/// it waits for the database to be made ready for this version (DatabaseReadiness): the first start after an update backs
/// it up and applies the updates, and a database a newer copy updated is refused there, in the panel. A server it can't
/// reach is asked why (IServerSetup): one that won't let the app in, as on a new PC, has the panel ask for the password
/// of PostgreSQL's postgres account, which sets the app's account up, then opens as usual, or on another PC's server of the
/// app's account itself; one that doesn't answer, or lets no other PC in, is said to, in words that say what to check.
/// </summary>
public sealed class SignInState : ScreenState
{
    private readonly IAccessSettingsEditor _access;
    private readonly AppLock _appLock;
    private readonly DatabaseReadiness _readiness;
    private readonly IServerSetup _server;
    private readonly ILogger _log;

    private bool _isLoaded;
    /// <summary>Whether it's known yet if a password is set: until then the panel shows neither form.</summary>
    public bool IsLoaded
    {
        get => _isLoaded;
        private set => RaiseAndSetIfChanged(ref _isLoaded, value);
    }

    private bool _isSettingUp;
    /// <summary>True when there's no password yet, so the panel asks for a new one.</summary>
    public bool IsSettingUp
    {
        get => _isSettingUp;
        private set => RaiseAndSetIfChanged(ref _isSettingUp, value);
    }

    private string _password = "";
    public string Password
    {
        get => _password;
        set => RaiseAndSetIfChanged(ref _password, value ?? "");
    }

    private string _confirmation = "";
    /// <summary>The new password typed a second time, when setting one up.</summary>
    public string Confirmation
    {
        get => _confirmation;
        set => RaiseAndSetIfChanged(ref _confirmation, value ?? "");
    }

    private bool _isSettingUpServer;
    /// <summary>True when the app can't sign in to PostgreSQL yet, so the panel asks for the password that sets it up.</summary>
    public bool IsSettingUpServer
    {
        get => _isSettingUpServer;
        private set => RaiseAndSetIfChanged(ref _isSettingUpServer, value);
    }

    private bool _needsRolePassword;
    /// <summary>
    /// True once the app's account turned out to be there already, made by another Windows user of the PC, and from the start
    /// where the server is another PC's: the panel then asks for that account's own password, not postgres's.
    /// </summary>
    public bool NeedsRolePassword
    {
        get => _needsRolePassword;
        private set => RaiseAndSetIfChanged(ref _needsRolePassword, value);
    }

    private string _serverPassword = "";
    /// <summary>The password typed to set the app's account up: postgres's, or the account's own (<see cref="NeedsRolePassword"/>).</summary>
    public string ServerPassword
    {
        get => _serverPassword;
        set => RaiseAndSetIfChanged(ref _serverPassword, value ?? "");
    }

    /// <summary>The app's account on PostgreSQL.</summary>
    public string Role => _server.Role;

    /// <summary>The PC the database is on, or null when it's this one.</summary>
    public string? OtherPc => _server.OtherPc;

    /// <summary>Reads whether a password is set, clearing what was typed and said last time.</summary>
    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SignInCommand { get; }

    public ScreenCommand SetPasswordCommand { get; }

    /// <summary>Sets the app's account on PostgreSQL up with <see cref="ServerPassword"/>, then opens the database.</summary>
    public ScreenCommand SetUpServerCommand { get; }

    public SignInState(IAccessSettingsEditor access, AppLock appLock, DatabaseReadiness readiness, IServerSetup server, ILogger logger)
        : base(logger)
    {
        _access = access;
        _appLock = appLock;
        _readiness = readiness;
        _server = server;
        _log = logger.ForContext<SignInState>();

        LoadCommand = new ScreenCommand(() =>
        {
            Password = "";
            Confirmation = "";
            ServerPassword = "";
            ErrorMessage = null;
            return LoadSafelyAsync(OpenAsync);
        });

        SignInCommand = new ScreenCommand(() => RunSafelyAsync(SignInAsync));
        SetPasswordCommand = new ScreenCommand(() => RunSafelyAsync(SetPasswordAsync));
        SetUpServerCommand = new ScreenCommand(() => RunSafelyAsync(SetUpServerAsync));
    }

    /// <summary>
    /// The database made ready, then whether a password is set. A database out of reach is asked about: the server that
    /// won't let the app in turns the panel to setting its account up, and one that doesn't answer is said to be so. Any
    /// other failure is shown as it is.
    /// </summary>
    private async Task OpenAsync()
    {
        try
        {
            await _readiness.EnsureReadyAsync();
        }
        catch (Exception failure) when (Failure.Of(failure).Text == Failure.UnreachableText)
        {
            var access = await CheckServerAsync();
            IsSettingUpServer = access == ServerAccess.NoAccount;
            switch (access)
            {
                case ServerAccess.NoAccount:
                    NeedsRolePassword |= OtherPc is not null;
                    _log.Information(failure, "PostgreSQL doesn't let the app in as {Role}: asking for the password that sets it up", _server.Role);
                    return;
                case ServerAccess.NotAnswering:
                    ShowFailure(failure);
                    ErrorMessage = OtherPc is { } off
                        ? $"The database is on {off}, which isn't answering ({_server.Server}). Check that {off} is on and on the "
                            + "shop's network, and that its PostgreSQL service (postgresql-x64-19) is running. Then press Try Again."
                        : $"PostgreSQL isn't answering on this PC ({_server.Server}). If it isn't installed yet, install "
                            + "PostgreSQL 19. If it is, start its service (postgresql-x64-19) in Windows' Services. Then press Try Again.";
                    return;
                case ServerAccess.NotLetIn:
                    ShowFailure(failure);
                    ErrorMessage = $"The database is on {OtherPc}, which doesn't let the shop's other PCs in. On {OtherPc}, run "
                        + "TinapayanRMS's setup and choose to let the other PCs use its database. Then press Try Again here.";
                    return;
                default:
                    throw;
            }
        }

        IsSettingUpServer = false;
        NeedsRolePassword = false;
        var settings = await _access.GetAsync(CancellationToken.None);
        IsSettingUp = !settings.HasPassword;
        IsLoaded = true;
    }

    /// <summary>Why the server can't be reached; null when even asking failed, which is logged, so the first failure is shown.</summary>
    private async Task<ServerAccess?> CheckServerAsync()
    {
        try
        {
            return await _server.CheckAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            _log.Warning(e, "Couldn't tell why the database is out of reach");
            return null;
        }
    }

    private async Task SetUpServerAsync()
    {
        var typed = ServerPassword;
        ServerPassword = "";
        if (NeedsRolePassword)
        {
            await _server.KeepPasswordAsync(typed, CancellationToken.None);
            _log.Information("Kept the password of {Role}, PostgreSQL's account for the app, for this Windows user", _server.Role);
        }
        else if (await _server.SetUpAsync(typed, CancellationToken.None) == AccountSetUp.AlreadyThere)
        {
            NeedsRolePassword = true;
            return;
        }
        else
        {
            _log.Information("Made {Role}, PostgreSQL's account for the app, and kept its password for this Windows user", _server.Role);
        }

        IsSettingUpServer = false;
        NeedsRolePassword = false;
        await OpenAsync();
    }

    private async Task SignInAsync()
    {
        var typed = Password;
        Password = "";
        if (_appLock.WaitLeft is { } wait && wait > TimeSpan.Zero)
        {
            ErrorMessage = WaitText(wait);
            return;
        }

        if (typed.Length == 0)
        {
            ErrorMessage = "Type the password.";
            return;
        }

        if (await _access.VerifyAsync(typed, CancellationToken.None))
        {
            await UnlockAsync();
            return;
        }

        // A password cleared since the panel opened (Reset-Password.ps1) can't be given: ask for a new one instead.
        if (!(await _access.GetAsync(CancellationToken.None)).HasPassword)
        {
            IsSettingUp = true;
            ErrorMessage = "There's no password any more: set a new one.";
            return;
        }

        _appLock.NoteWrongTry();
        ErrorMessage = _appLock.WaitLeft is { } waitNow && waitNow > TimeSpan.Zero
            ? $"That isn't the password. {WaitText(waitNow)}"
            : "That isn't the password.";
    }

    private async Task SetPasswordAsync()
    {
        var (typed, again) = (Password, Confirmation);
        Password = "";
        Confirmation = "";
        PasswordRules.EnsureValid(typed);
        PasswordRules.EnsureMatches(typed, again);

        if ((await _access.GetAsync(CancellationToken.None)).HasPassword)
        {
            IsSettingUp = false;
            ErrorMessage = "A password has been set already: sign in with it.";
            return;
        }

        await _access.CreatePasswordAsync(typed, CancellationToken.None);
        await UnlockAsync();
    }

    private async Task UnlockAsync()
    {
        var settings = await _access.GetAsync(CancellationToken.None);
        _appLock.SetAutoLockMinutes(settings.AutoLockMinutes);
        IsSettingUp = false;
        _appLock.Unlock();
    }

    private static string WaitText(TimeSpan wait) =>
        $"Too many wrong tries: wait {Math.Ceiling(wait.TotalSeconds):0} seconds, then try again.";
}
