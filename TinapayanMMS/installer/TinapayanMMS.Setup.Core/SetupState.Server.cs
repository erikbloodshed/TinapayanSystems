namespace TinapayanMMS.Setup.Core;

/// <summary>The MMS Server page: the servers found on the network, or one typed, each checked before it's taken.</summary>
public sealed partial class SetupState
{
    private string typedAddress = "";
    private ServerCheck? checkedServer;
    private bool installAnyway;
    private bool trustCertificate = true;

    /// <summary>The MMS Servers that answered on the network, checked.</summary>
    public IReadOnlyList<ServerCheck> FoundServers { get; private set; } = [];

    public bool Searching { get; private set; }

    public bool CheckingServer { get; private set; }

    /// <summary>The server's address, typed or picked from <see cref="FoundServers"/>.</summary>
    public string TypedAddress
    {
        get => typedAddress;
        set
        {
            if (string.Equals(typedAddress, value, StringComparison.Ordinal))
            {
                return;
            }

            typedAddress = value ?? "";
            checkedServer = FoundServers.FirstOrDefault(found => found.Answered && ServerAddressRules.Same(found.Address, typedAddress));
            installAnyway = false;
            ServerProblem = null;
            Changed();
        }
    }

    /// <summary>The server picked in the list.</summary>
    public ServerCheck? SelectedServer
    {
        get => checkedServer is { } found && FoundServers.Contains(found) ? found : null;
        set
        {
            if (value is not null)
            {
                TypedAddress = value.Address;
            }
        }
    }

    /// <summary>The check of the address, when it's been checked.</summary>
    public ServerCheck? CheckedServer => checkedServer;

    /// <summary>Why the address can't be taken: not one, or no MMS Server answered there.</summary>
    public string? ServerProblem { get; private set; }

    /// <summary>The server didn't answer, and the app on this PC is to be set to it all the same.</summary>
    public bool InstallAnyway
    {
        get => installAnyway;
        set
        {
            installAnyway = value;
            Changed();
        }
    }

    /// <summary>The app on this PC trusts the checked server's certificate from the start (its fingerprint).</summary>
    public bool TrustCertificate
    {
        get => trustCertificate;
        set
        {
            trustCertificate = value;
            Changed();
        }
    }

    public string SearchText => Searching ? "Looking for MMS Server on the shop's network…"
        : FoundServers.Count == 0 ? "No MMS Server answered on the shop's network. Type the server PC's name below."
        : FoundServers.Count == 1 ? "This MMS Server answered on the shop's network:"
        : "These MMS Servers answered on the shop's network:";

    /// <summary>The checked server's version isn't this setup's: the app and MMS Server work together on one version.</summary>
    public string? VersionNote =>
        CheckedServer is { Answered: true, Version: { } version } && Version.TryParse(version, out var server)
        && Version.TryParse(Machine.SetupVersion, out var mine) && server != mine
            ? server < mine
                ? $"That MMS Server is version {version}, older than this setup's {Machine.SetupVersion}: update the server's PC to {Machine.SetupVersion} too."
                : $"That MMS Server is version {version}, newer than this setup's {Machine.SetupVersion}: install version {version}'s setup here instead."
            : null;

    /// <summary>On the Role page: another PC answers as MMS Server already, and this one is to be the server's.</summary>
    public string? OtherServerNote =>
        Role == PcRole.Server && FoundServers.FirstOrDefault(found => !IsThisPc(found.Name)) is { } other
            ? $"MMS Server already answers on {other.Name}. A shop has one server's PC: choose this only to move the server here."
            : null;

    private bool ServerPageReady =>
        ServerAddressRules.TryNormalize(TypedAddress, out _, out _)
        && (CheckedServer is null || CheckedServer.Answered || InstallAnyway);

    /// <summary>The address the app will reach, and the fingerprint it will trust from the start.</summary>
    private (string? Address, string? Fingerprint) ChosenServer() =>
        ServerAddressRules.TryNormalize(TypedAddress, out var address, out _)
            ? (address, CheckedServer is { Answered: true } found && TrustCertificate ? found.Fingerprint : null)
            : (null, null);

    /// <summary>Looks for MMS Servers on the network again.</summary>
    public async Task SearchAsync()
    {
        if (Searching)
        {
            return;
        }

        Searching = true;
        Changed();
        try
        {
            FoundServers = [.. (await servers.FindAsync(pageWork.Token).ConfigureAwait(true)).Where(found => found.Answered)];
        }
        catch (OperationCanceledException)
        {
            // The page was left.
        }
        finally
        {
            Searching = false;
        }

        if (PickOnlyServer())
        {
            return;
        }

        if (checkedServer is null && TypedAddress.Length > 0)
        {
            checkedServer = FoundServers.FirstOrDefault(found => ServerAddressRules.Same(found.Address, typedAddress));
        }

        Changed();
    }

    /// <summary>Checks the typed address: MMS Server's version and certificate, or why none answered.</summary>
    public async Task CheckAddressAsync()
    {
        if (!ServerAddressRules.TryNormalize(TypedAddress, out var address, out var problem))
        {
            ServerProblem = problem;
            Changed();
            return;
        }

        CheckingServer = true;
        typedAddress = address;
        Changed();
        try
        {
            var check = await servers.CheckAsync(address, null, pageWork.Token).ConfigureAwait(true);
            if (string.Equals(typedAddress, address, StringComparison.Ordinal))
            {
                checkedServer = check;
                ServerProblem = check.Problem;
                trustCertificate = true;
            }
        }
        catch (OperationCanceledException)
        {
            // The page was left.
        }
        finally
        {
            CheckingServer = false;
            Changed();
        }
    }

    /// <summary>One server found, and nothing typed on the MMS Server page: it's the shop's, so it's picked.</summary>
    private bool PickOnlyServer()
    {
        if (typedAddress.Length > 0 || Page != SetupPage.Server || FoundServers.Count != 1 || IsThisPc(FoundServers[0].Name))
        {
            return false;
        }

        TypedAddress = FoundServers[0].Address;
        return true;
    }

    private bool IsThisPc(string name) =>
        string.Equals(name, Machine.ComputerName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase);
}
