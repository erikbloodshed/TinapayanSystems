# 0034. The setup the business's apps share

**Status:** Accepted, 2026-12-12, the owner, with the plan to manage the business's four apps as one repository. The
repository's [ADR 0003](../../../docs/adr/0003-one-setup.md) decides it for the four; this one says what of TinapayanMMS's
setup stays its own, and supersedes ADR 0029 and ADR 0031 where they say the setup's rules are a project of this app's.

## Context

This app's setup was written first, and TinapayanRMS's from it. Each then got fixes the other didn't: RMS's checks who
signed a download, cuts a torn last line off the journal, puts back nested registry keys and keeps passwords off command
lines; this one waits for a stopped service's process to end.

## Decision

- **The transaction, the payload, the prerequisites and the Windows and PostgreSQL steps are the shared setup's**
  (`Tinapayan.Shared.Setup`), and so are the run from start to end, its log, its recovery and its command line
  (`Tinapayan.Shared.Setup.Terminal`: `SetupWork`, `SetupCommandLine`). Both setups' fixes are in them.
- **`installer/TinapayanMMS.Setup` keeps what's this app's**, in one project: what a server's PC or a workstation is asked
  (`SetupFlow`, `Questions`), its plan and steps (`InstallPlanRules`, `StepFactory`), and `Servers/`: finding and checking
  MMS Server, and setting it up. No other app has a server and workstations, so the shared flow isn't stretched to fit.
  `TinapayanMMSApp` says what the app is. It references the terminal project alone (`LayerTests.MayReference`).
- **What ADR 0031 decided about how the setup works stands**: its questions, its two phases, its switches and exit codes.
- **The postgres password is kept in `%ProgramData%\Tinapayan\Postgres`**, one place for the business's apps;
  `%ProgramData%\TinapayanMMS\Postgres` is still read. `Setup-Server.ps1` keeps it there too.
- An uninstall runs from a copy in setup's own `Run` folder, not the user's temp folder, where a program of theirs could
  swap it; setup's copy of itself, where it's still running, is moved aside and goes as Windows next starts.

## Consequences

- `Setup.Tests` keeps the tests of what's this app's; the rest is `Tinapayan.Shared.Setup.Tests`, on a made-up app. The
  database's copy is tested in TinapayanRMS's `Setup.Tests`, as it's the same step.
- An install an older setup left unfinished is finished by that setup's own copy, which its recovery task runs as Windows
  starts. The shared journal is a format of its own (2), as the older ones keep a registry key another way: a setup that
  finds one says which setup wrote it, and changes nothing.
