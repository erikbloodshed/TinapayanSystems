namespace TinapayanMMS.Setup.Core;

/// <summary>What a run with nobody to ask was given on its command line (<c>/quiet</c>, <c>/passive</c>).</summary>
/// <param name="Action">What Burn was asked: install, repair, modify or uninstall.</param>
/// <param name="Role"><c>Role=Server</c> or <c>Role=Workstation</c>, or null.</param>
public sealed record UnattendedRequest(BurnAction Action, string? Role, string? ServerAddress, string? ServerFingerprint, string? PostgresPassword);

/// <summary>
/// A run with nobody to ask (docs/adr/0029), for IT: what the pages would have asked comes from the command line
/// (<c>Role=</c>, <c>ServerAddress=</c>, <c>ServerFingerprint=</c>, <c>PostgresPassword=</c>), or from what's installed.
/// Whatever it lacks stops it before anything is changed, saying which.
/// </summary>
public sealed partial class SetupState
{
    /// <summary>Starts the run, or says why it can't (Burn's log has it too, and setup ends with 1603).</summary>
    public string? RunUnattended(Machine machine, UnattendedRequest request)
    {
        if (!TryRole(request.Role, out var given))
        {
            return Refuse($"Role={request.Role} isn't a role: give Role=Server or Role=Workstation.");
        }

        Detected(machine, request.Action == BurnAction.Uninstall);
        if (start == Start.Newer)
        {
            return Refuse(NewerText);
        }

        ChooseUnattended(machine, request.Action, given);
        return TakeServer(request) ?? TakePassword(request.PostgresPassword) ?? Install();
    }

    private string? Install()
    {
        BeginInstall();
        return Page == SetupPage.Failed ? FailureText : null;
    }

    private static bool TryRole(string? named, out PcRole? role)
    {
        role = null;
        if (named is not { Length: > 0 })
        {
            return true;
        }

        role = string.Equals(named, nameof(PcRole.Server), StringComparison.OrdinalIgnoreCase) ? PcRole.Server
            : string.Equals(named, nameof(PcRole.Workstation), StringComparison.OrdinalIgnoreCase) ? PcRole.Workstation
            : null;
        return role is not null;
    }

    // What to do: a repair, a change of role on a PC with this setup, an update, or a first install as the role given.
    private void ChooseUnattended(Machine machine, BurnAction action, PcRole? given)
    {
        if (action == BurnAction.Repair || action == BurnAction.Modify)
        {
            start = Start.Change;
            change = SetupAction.Repair;
        }

        if (action != BurnAction.Uninstall && machine.SetupInstalled && given is { } wanted && wanted != machine.InstalledRole)
        {
            start = Start.Change;
            change = wanted == PcRole.Server ? SetupAction.AddServer : SetupAction.RemoveServer;
        }

        if (start == Start.FirstInstall)
        {
            role = given ?? PcRole.Workstation;
        }
    }

    // The server's address: the one given, or, on a workstation, the one installed. A workstation's first one must be given.
    private string? TakeServer(UnattendedRequest request)
    {
        typedAddress = request.ServerAddress ?? "";
        if (typedAddress.Length > 0 && !ServerAddressRules.TryNormalize(typedAddress, out _, out var problem))
        {
            return Refuse($"ServerAddress={request.ServerAddress}: {problem}");
        }

        var needsAddress = Action is SetupAction.RemoveServer or SetupAction.ChangeAddress
                           || (Action == SetupAction.Install && RoleAfter == PcRole.Workstation);
        if (needsAddress && typedAddress.Length == 0)
        {
            return Refuse("A workstation needs MMS Server's address: give ServerAddress=, such as ServerAddress=office-pc.");
        }

        if (request.ServerFingerprint is { Length: > 0 } fingerprint)
        {
            checkedServer = new ServerCheck(typedAddress, ServerCheck.NameIn(typedAddress), null, fingerprint, null);
            trustCertificate = true;
        }

        return null;
    }

    private string? TakePassword(string? given)
    {
        if (!Needs.AsksPassword || Action is not (SetupAction.Install or SetupAction.Update or SetupAction.AddServer))
        {
            return null;
        }

        if (given is not { Length: > 0 } password)
        {
            return Refuse("PostgreSQL 19 was installed on this PC by someone else: give its postgres account's password, PostgresPassword=.");
        }

        if (PostgresInstallRules.PasswordProblem(password) is { } problem)
        {
            return Refuse(problem);
        }

        postgresPassword = password;
        return null;
    }

    private string Refuse(string reason)
    {
        Fail(reason, ExitCodes.Failed);
        return reason;
    }
}
