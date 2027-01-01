# 0031. A terminal setup of our own, with its own rollback, and no WiX

**Status:** Accepted, 2026-12-10, the owner: "i have that v5 of Wix toolset is out of support. can you suggest other way
to install this app on another pc? how about running the installer but it shows a terminal showing installation status
ala linux style?" Told the MSI's automatic rollback would be lost: "you can figure this out to add this feature to our
commandline installer." Supersedes ADR 0029, but for its rules on the postgres password, which stand.
Superseded in part by [ADR 0034](0034-the-setup-the-apps-share.md): its rules and transaction are the business's apps' shared setup's.
Amended 2026-12-23 (below).

## Context

- **WiX v5's free security fixes ended on 2026-02-05**; v6's end on 2027-02-05, and v7 asks for the Open Source
  Maintenance Fee. The setup (ADR 0029, a Burn bundle with a WPF window) and the MSI are WiX 5's. An installer runs as an
  administrator, and its engine and custom actions are where a security fix matters most.
- **What the MSI gave that a program doesn't is a transaction**: a failure or a cancel puts its files, registry values,
  service, firewall rules and shortcuts back. It never covered the database, which MMS Server brings up to its version as
  it starts, after a Before update backup (ADR 0008).
- **MMS Server updates the database before it tells Windows it has started**, and Windows waits about 30 seconds for a
  service to connect (`StartServiceCtrlDispatcher`); a backup and the updates on a large database can take longer, and the
  start fails part-way.
- **`%ProgramData%\TinapayanMMS\Backups` let every Windows user of the server's PC read each backup**, the whole database,
  and add a file there for `Undo-Update.ps1` to restore as the newest.

## Decision

- **`TinapayanMMS-Setup.exe` is a .NET 11 console program, compiled ahead of time (NativeAOT)**
  (`installer/TinapayanMMS.Setup`): one file that needs nothing installed to run, Windows asked for an administrator
  once as it starts, the app and MMS Server inside it, appended to the exe with their SHA-256. `-Offline` puts the
  prerequisites inside too. Its prompts and progress are Spectre.Console's (0.58, which declares itself NativeAOT-ready),
  and it reads as a Linux package manager does: `::` sections, a line per step, `==>` at the end.
- **Two phases.** Phase A installs what TinapayanMMS needs, and it stays: the WebView2 Runtime, the .NET and ASP.NET Core
  Runtimes 11 and PostgreSQL 19 with pgAdmin, each downloaded once and checked against `prerequisites.json` before it
  runs. Phase B is a transaction over everything that is TinapayanMMS's own: its files, settings, service, firewall rules,
  shortcuts, Apps & features entry, and the business's database.
- **The transaction keeps a write-ahead journal**: before a step changes anything, it records what it will change and how
  to put it back. A failure, Ctrl+C, a closed window, a crash or a power cut rolls Phase B back: at once, or by a startup
  task setup registers as SYSTEM, or by setup's next run. The new version is staged beside the old and swapped in by
  renames. The database is copied (`CREATE DATABASE … TEMPLATE`) before it's updated, and put back by renames. The
  MSI's one-time removal is undone by reinstalling a copy of its cached package. The transaction commits only once MMS
  Server answers `/status` with the new version; after that, a failure is a warning, not a rollback.
- **Setup updates the database itself before it starts the service**: `TinapayanMMS.Server.exe --update-database`, which
  says which updates it applied and which backup it took first. MMS Server still checks as it starts, and finds nothing
  left to do.
- **The backups folder is kept as the server folder is**: for the service, SYSTEM and Administrators alone
  (`Setup-Server.ps1`), by every install, update and repair (`KeepBackupsStep`, 2026-12-23). A server given its data folder reads that folder's `server.json`, never the business's, and keeps its
  backups beside it, so a test copy of the server, or one run by hand, can't reach the business's. (Until 2026-12-14 setup's
  own `--update-database` lost the folder it was given, and a test copy updated the business's database: `ServerCommands`
  keeps such commands apart now, and `Test-Setup.ps1` stops at any database but the test copy's.)
- **ADR 0029's rules on the postgres password stand**: asked once at most on a PC, made and kept for its administrators
  where setup installs PostgreSQL, never asked of a workstation, and the `tinapayanmms` role's never asked at all. So do
  finding the server (ADR 0030), Change's choices and the switches for IT, now `--server`, `--workstation <pc>` and the
  like.
- **Its tests fake only what needs an administrator and changes the PC** (ADR 0014, amended): services, firewall rules,
  msiexec and the scheduled task. The rollback is tested by failing every step in turn, over real folders, the registry
  and PostgreSQL; the rest runs for real on a test copy of the server on a developer's PC (`--test-instance`), never the
  business's.

## Consequences

- No WiX: no engine out of support running as an administrator, and no MSI for `msiexec`; IT uses the setup's switches.
- A failed update puts the database back as well as the program, which the MSI never could.
- The install, the rollback and the uninstall are code of ours to keep right, where Windows Installer had them for
  free; the tests that fail each step, and the test copy, are how they're kept right.
- Building the setup needs Visual Studio's C++ tools, for NativeAOT's linker. CI builds and tests the projects, not the
  exe.
- The setup isn't signed yet: SmartScreen warns on a PC's first run, and an antivirus may look harder at an unsigned exe
  carrying a payload. Signing it is for later.
- Phase 15's WPF window and Burn bundle are retired; their rules carry over, in `TinapayanMMS.Setup.Core`.

## Rejected

- **WiX v6 or v7 with the maintenance fee, or FireGiant's paid support for v5**: a fee for the business's own app, and the
  MSI still couldn't put the database back.
- **Inno Setup**: free and maintained, but a wizard's window rather than the terminal the owner asked for, and its
  rollback is the files' alone.
- **A PowerShell setup** (a zip with an `Install.cmd`): a zip to unpack, PowerShell's execution policy in the way, and
  hard to test.
- **A self-contained single-file console program instead of NativeAOT**: no C++ tools needed, but larger and slower to
  start. It stays the fallback should NativeAOT ever not fit.
- **Velopack or Squirrel**: made for an app updating itself in the user's own folder, not for a Windows service and a
  database.
- **MSIX**: a package that must be signed by a certificate every PC trusts, and no service run the way MMS Server runs.
- **Rolling the database back from MMS Server's own `pg_dump` backup**: slower, and a restore can fail where a rename
  can't. The backup is still taken, for `Undo-Update.ps1`.

## Amended 2026-12-23: MMS Server tells Windows it has started first

It updates the database after telling Windows, not before: a server that waited for PostgreSQL, still recovering after a
power cut, ran out of Windows' 30 seconds and stayed stopped (`docs/plan/server.md`, Starting). Setup still updates the
database itself first (`--update-database`), so that an update that fails is setup's to say and to put back.

## Amended 2026-12-23: every update closes the backups folder

Setup closed it only as it set MMS Server up in PostgreSQL, which is done once. The business's server was set up before that, so its
folder stayed open through every update since: any Windows user of its PC could read the whole database there. It's a step of
its own now, in every install, update and repair, right after the service's, as Windows must know the service's account first.
It closes the folder setup gives MMS Server, never one `Backups:Folder` names, which may hold more than its backups; and a file
another user had put there before stays theirs to change.
