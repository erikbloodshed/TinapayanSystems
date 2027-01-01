# 0023. A terminal setup of our own, with its own rollback, and no WiX

**Status:** Accepted, 2026-12-11, the owner: "i drop Wix toolset in TinapayanMMS codebase. do the same and convert to
cli installation. follow what TinapayanMMS has done for it." Asked where RMS differs from MMS, they chose setup bringing
the database up to date itself, as MMS's setup does, and setup installing what a PC lacks, as MMS's does. It follows
TinapayanMMS's record of 2026-12-10 on its terminal setup, and that repository's rules on the postgres password, and it
supersedes [ADR 0021](0021-recipe-api-windows-service-in-the-msi.md) where that one says *the MSI*: the Recipe API stays a
Windows service, with the account, data folder and firewall rule 0021 gave it, installed by setup.

## Context

- **WiX v5's free security fixes ended on 2026-02-05**; v6's end on 2027-02-05, and from v6 on WiX asks for the Open
  Source Maintenance Fee, which held RMS at 5.0.2 (the owner's choice, 2026-11-15). The MSI is WiX 5's
  (`installer/Package.wxs`), and an installer runs as an administrator: its engine and custom actions are where a security
  fix matters most. TinapayanMMS left WiX for a setup of its own on 2026-12-10, and the business's apps install the same way.
- **What the MSI gave that a program doesn't is a transaction**: a failure or a cancel put back its files, registry
  values, the Recipe API's service and firewall rule, and the shortcuts. It never covered the database. The app brings
  that up to its version the first time it opens after an install, after a Before update backup (`IDatabaseUpdater`),
  and until someone opens it the Recipe API, already the new version, answers TinapayanBMS with 503 ("out of date").
- **The MSI installs nothing it needs.** A PC without the .NET 11 Runtime stops it with a link. The ASP.NET Core Runtime
  11 (for the Recipe API) and PostgreSQL 19 come by hand; then `Setup-Database.ps1`, and for the Recipe API
  `New-DatabaseReader.ps1` and `Setup-RecipeApi.ps1`, in an administrator PowerShell; and where `Setup-Database.ps1`
  didn't run, the app asks for postgres's password the first time it opens.

## Decision

- **`TinapayanRMS-Setup.exe` is a .NET 11 console program, compiled ahead of time (NativeAOT)**
  (`installer/TinapayanRMS.Setup`): one file that needs nothing installed to run, Windows asked for an administrator
  once as it starts, the app, the Recipe API and the administrator's scripts inside it, appended to the exe with their
  SHA-256. `Build-Installer.ps1 -Offline` puts the prerequisites inside too. Its prompts and progress are
  Spectre.Console's, and it reads as a Linux package manager does: `::` sections, a line per step, `==>` at the end. Its
  rules, its transaction and the steps that change Windows are `installer/TinapayanRMS.Setup.Core`, with no console in
  it, tested by `tests/TinapayanRMS.Setup.Tests`.
- **Two phases.** Phase A installs what TinapayanRMS needs, and it stays: the WebView2 Runtime, the .NET Runtime 11, the
  ASP.NET Core Runtime 11 where the Recipe API goes, and PostgreSQL 19 with pgAdmin, each downloaded once and checked
  against `installer/prerequisites.json` before it runs. Phase B is a transaction over everything that is TinapayanRMS's
  own: its files (the app, the Recipe API, the scripts), its settings (`installation.ini`, `HKLM\Software\TinapayanRMS`),
  the Recipe API's service and firewall rule, the shortcuts, the Apps & features entry, and the database.
- **The transaction keeps a write-ahead journal**: before a step changes anything, it records what it will change and how
  to put it back. A failure, Ctrl+C, a closed window, a crash or a power cut rolls Phase B back: at once, or by a startup
  task setup registers as SYSTEM while it runs, or by setup's next run. The new version is staged beside the old and
  swapped in by renames. The MSI's one-time removal is undone by reinstalling a copy of its cached package. The
  transaction commits only once the database is up to date and, where the Recipe API is installed, it answers `/status`
  as the new version; after that, a failure is a warning, not a rollback.
- **Setup sets PostgreSQL up for the Windows user installing**, as `Setup-Database.ps1` does by hand: the `tinapayanrms`
  role, made as postgres where it isn't there, and its password in that user's own `%APPDATA%\postgresql\pgpass.conf`;
  with the Recipe API, its reader role (`New-DatabaseReader.ps1`'s) and its data folder, key and role
  (`Setup-RecipeApi.ps1`'s), the key shown once at the end, for TinapayanBMS. A PC set up already keeps what it has.
  Setup does it in C#, through `psql` with a password file of its own, rather than by running those scripts, so each
  thing it makes is a step its rollback undoes (the role dropped, the user's `pgpass.conf` put back). **PostgreSQL is on
  port 5432 alone**: the app's connection string names no port, so setup installs PostgreSQL 19 there, and stops before
  it installs anything where 5432 is taken by something else or the PostgreSQL 19 here was installed on another port
  (`PostgresPortRules`), rather than give the app a port to remember.
- **Setup brings the database up to date itself, before the Recipe API starts**: `TinapayanRMS.Maui.exe
  --update-database`, which does with no window what the app does as it opens (a restore cut short put back, a Before
  update backup, then the updates) and says what it did. The database is copied aside first (`CREATE DATABASE …
  TEMPLATE`) and put back by renames. It runs as the Windows user installing, with the role's password from their own
  `pgpass.conf`. Where they have none and the role is there (another Windows user's setup made it), setup doesn't give the
  role a new password, which every other user's file holds: it leaves the update to the app as it opens, as before, and
  says so. So does the update itself where the backups folder is kept for another Windows user (it's the app's user's
  alone, since 2026-12-04), as its Before update backup, taken as the user installing, would take the folder from them.
  The app still checks as it opens, and finds nothing left to do.
- **TinapayanMMS's rules on the postgres password are taken as they are**: asked once at most on a PC. Where setup
  installs PostgreSQL, it makes the password (32 letters and digits) and keeps it in
  `%ProgramData%\TinapayanRMS\Postgres\pgpass.conf`, for Administrators and SYSTEM alone, before PostgreSQL is installed
  with it, so a cancelled or failed install never leaves a password nobody knows, and shows it once at the end, for
  pgAdmin. Where someone else installed PostgreSQL, it's asked once, checked as it's typed, and kept the same way. The
  `tinapayanrms` role's password is never asked of the installer.
- **Its questions** are the database's name (the one installed before, `tinapayanrms` on a new PC), whether this PC runs
  the Recipe API (as it did before), and the postgres password where one is needed. Run again, or from Apps & features,
  it updates, adds or removes the Recipe API, repairs or uninstalls. IT answers with switches: `--database <name>`,
  `--recipe-api`, `--no-recipe-api`, `--postgres-password <password>`, `--repair`, `--uninstall` and `--yes`.
- **Its tests fake only what needs an administrator and changes the PC** (ADR 0006, amended): services, firewall rules,
  msiexec and the scheduled task. The rollback is tested by failing every step in turn, over real folders, the registry
  and PostgreSQL; the rest runs for real on a test copy on the developer's PC (`--test-instance`), never the business's
  install.

## Consequences

- No WiX: no engine out of support running as an administrator, and no MSI for `msiexec`; IT uses the setup's switches.
  `global.json` loses the WiX SDK, and `Directory.Packages.props` WiX's extensions.
- A failed update puts the database back as well as the program, which the MSI never could, and the Recipe API answers
  as the new version as soon as setup ends, not once someone opens the app.
- A new PC needs only the setup file, and internet where something is missing (or the offline setup). The scripts stay,
  for what setup doesn't do: a backup restored onto a new PC (`Setup-Database.ps1 -Backup`), a new reader password,
  going back from an update (`Undo-Update.ps1`).
- The app's WinUI class answers `--update-database` before it opens a window: a start setup asks for shows none, claims
  no single-instance lock and ends with the update's exit code.
- The install, the rollback and the uninstall are code of ours to keep right, where Windows Installer had them for
  free; the tests that fail each step, and the test copy, are how they're kept right.
- Building the setup needs Visual Studio's C++ tools, for NativeAOT's linker. CI builds and tests the projects, not the
  exe.
- The setup isn't signed yet: SmartScreen warns on a PC's first run, and an antivirus may look harder at an unsigned exe
  carrying a payload. Signing it is for later.
- The postgres password is kept on the PC, readable by its administrators, as `pgpass.conf` keeps the `tinapayanrms` one
  for its Windows user.

## Rejected

- **WiX v6 or v7 with the maintenance fee, or FireGiant's paid support for v5**: a fee for the business's own app, and the
  MSI still couldn't put the database back.
- **Inno Setup**: free and maintained, but a wizard's window rather than the terminal TinapayanMMS's setup has, and its
  rollback is the files' alone.
- **A PowerShell setup** (a zip with an `Install.cmd`): a zip to unpack, PowerShell's execution policy in the way, and
  hard to test.
- **A self-contained single-file console program instead of NativeAOT**: no C++ tools needed, but larger and slower to
  start. It stays the fallback should NativeAOT ever not fit.
- **Velopack or Squirrel**: made for an app updating itself in the user's own folder, not for a Windows service and a
  database.
- **MSIX**: a package that must be signed by a certificate every PC trusts, and no service run the way the Recipe API
  runs.
- **Rolling the database back from the Before update backup**: slower, and a restore can fail where a rename can't. The
  backup is still taken, for `Undo-Update.ps1`.
- **A console program of its own for `--update-database`**, as TinapayanMMS has it in its server, a console program: a
  second exe to publish beside the app and keep in step with it, where the app's own exe does it before it opens a
  window, on every PC that has the app. A `Main` of the app's own was tried first: WinUI needs its thread
  single-threaded (STA), which `[STAThread]` doesn't give an `async Main`, and a synchronous one would block on the
  update, which the gates refuse (`BannedSymbols.txt`).
- **TinapayanMMS's setup code shared as a package**: the two repositories change on their own days, and RMS's copy is
  cut to its own install (no server to find on the network, no workstation's role, a service only where the Recipe API
  goes); each is tested in its own repository.
