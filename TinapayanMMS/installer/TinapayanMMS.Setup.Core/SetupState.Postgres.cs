namespace TinapayanMMS.Setup.Core;

/// <summary>
/// PostgreSQL's postgres account on the server's PC (docs/adr/0029): its password asked once, where someone else installed
/// PostgreSQL, and checked as it's typed; made by setup where it installs PostgreSQL; and the port PostgreSQL gets.
/// </summary>
public sealed partial class SetupState
{
    private string postgresPassword = "";
    private int? postgresPort;
    private int? installPort;

    /// <summary>The password typed on the PostgreSQL page (a password box, which can't be bound).</summary>
    public string PostgresPassword => postgresPassword;

    public bool CheckingPostgres { get; private set; }

    public string? PostgresProblem { get; private set; }

    /// <summary>Where the password typed can't be checked yet: PostgreSQL is installed again on the folder it left.</summary>
    public bool PostgresUnchecked => Needs.Password == PasswordSource.AskUnchecked;

    public void SetPostgresPassword(string password)
    {
        if (string.Equals(password, postgresPassword, StringComparison.Ordinal))
        {
            return;
        }

        postgresPassword = password ?? "";
        postgresPort = null;
        PostgresProblem = PostgresInstallRules.PasswordProblem(postgresPassword);
        Changed();
    }

    /// <summary>Checks the typed password against this PC's PostgreSQL 19, keeping the port it answered on.</summary>
    public async Task<bool> CheckPostgresAsync()
    {
        CheckingPostgres = true;
        PostgresProblem = null;
        Changed();
        try
        {
            var typed = postgresPassword;
            var result = await postgres.CheckAsync(Machine, typed, pageWork.Token).ConfigureAwait(true);
            if (!string.Equals(typed, postgresPassword, StringComparison.Ordinal))
            {
                return false;
            }

            postgresPort = result.Port;
            PostgresProblem = result.Problem;
            return result.Right;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            CheckingPostgres = false;
            Changed();
        }
    }

    /// <summary>The port PostgreSQL is installed on, where setup installs it: 5432, or the first free one after it.</summary>
    private void ChoosePostgresPort() =>
        installPort = Needs.PostgreSql && SetupPlanRules.InstallsPrerequisite(Needs, Action, SetupPackages.PostgreSql)
            ? PostgresPortRules.Choose(host.IsPortFree)
            : null;
}
