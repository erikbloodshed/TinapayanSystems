using System.Runtime.CompilerServices;
using WixToolset.BootstrapperApplicationApi;

namespace TinapayanMMS.Setup;

/// <summary>
/// TinapayanMMS.Setup.exe (docs/adr/0029): Burn's bootstrapper application, setup's window; or, run by the bundle's
/// PostgreSql package with --install-postgres, the step that keeps PostgreSQL's password and installs it
/// (<see cref="PostgresStep"/>).
/// </summary>
internal static class Program
{
    private static int Main(string[] args) =>
        args.Length > 0 && args[0] == PostgresStep.Switch ? PostgresStep.Run(args) : RunSetup();

    // Apart from Main, so the PostgreSql package's run, which has no Burn API beside it, never loads it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunSetup()
    {
        ManagedBootstrapperApplication.Run(new SetupApplication());
        return 0;
    }
}
