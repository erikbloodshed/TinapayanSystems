# 0003. One setup for the four apps

Accepted 2026-12-12. Takes over TinapayanRMS's ADR 0023 and TinapayanMMS's ADR 0031 where they say the setup's rules, steps and
terminal program are the app's own; what those records decided about how a setup works stands.

## Why

TinapayanRMS and TinapayanMMS each had a terminal setup of about 6,000 lines, one ported from the other, and TinapayanBMS
and TinapayanSMS were still installed by MSIs built with WiX 5, whose free security fixes ended on 2026-02-05. Two more
ports would have made four copies of a program that runs as an administrator. Each setup also kept the postgres password in a
folder of its own, so the second app installed on a PC asked for a password the first one had made.

## Decision

- **`Tinapayan.Shared.Setup` is the setup's rules, its transaction with rollback and its Windows steps;
  `Tinapayan.Shared.Setup.Terminal` is what it asks and says, and the run from start to end** (`SetupProgram`). Both are
  TinapayanRMS's, the newer.
- **An app's setup is a small exe that hands them an `AppDescription`**: its names, its exe, its role in PostgreSQL, the
  upgrade code of the MSI it had, and what it runs as a Windows service, its API say, if anything. An app with none is asked nothing
  about one. Each exe stays its own (`<app>-Setup.exe`), built and versioned with its app.
- **An app whose PCs aren't all one shape keeps its own questions and plan**: TinapayanMMS has a server's PC and
  workstations, so its exe derives its run and its command line from the shared ones (`SetupWork`, `SetupCommandLine`) and
  plans over the same transaction and steps (its ADR 0034).
- **The setups are built by one script** (`scripts/Build-Setup.ps1`, which each app's `Build-Installer.ps1` calls) and
  install the same prerequisites (`Shared/installer/prerequisites.json`). Run by itself, it hands over to the app's own, which
  knows the app's service. One built without it (2026-12-15, RMS 1.0.774) failed at the Recipe API's start and put itself
  back, so a setup isn't packed without the exes its `AppDescription` names.
- **The postgres password is kept once on a PC**, in `%ProgramData%\Tinapayan\Postgres`, for its administrators alone. A
  setup reads the places the earlier setups kept it in (`AppDescription.EarlierPasswordPlaces`) where that one has none,
  and leaves them as they are, as an older setup may still look there. A kept one PostgreSQL refuses is asked for again.
- **The folders only setup makes in ProgramData are the administrators'**: one already there that someone else made is taken
  away first, with what they put in it (`Folders.TakeOver`), as anyone may make a folder there.
- **A service that doesn't start is said with why**, read from its own log before the install is put back, which takes a first
  install's log away with its folder (`ServiceLog`, 2026-12-23). Each service logs to files in its data folder's `logs`.
- **An app's section of the database the apps share is made by its setup**, and its data moved there
  ([0004](0004-the-data-moves-into-one-database.md)).
- **Setup uses no app's code, no EF Core and no Npgsql**: it reaches a database through `psql` and the app's own
  `--update-database`. Its terminal project alone uses Spectre.Console (`LayerTests`, in `Tinapayan.Shared.Setup.Tests`).
- **Its tests run on an app made up for them** (`TestApps`). What's checked against an app's own rules, or needs its test
  database, stays in that app's `Setup.Tests`.

- **The administrator's scripts are one copy too** (`Shared/installer/scripts`, 2026-12-13): `Setup-Database`, `Undo-Update`,
  `Reset-Password`, the app's removal and, for an app with an API, its reader role and its service. Each reads what the app
  is from `app.psd1` beside it, which the app's `Setup.Tests` holds to its `AppDescription`, as a script can't read that.
  `Build-Setup.ps1` puts them in the setup under the names the manuals give.

## Turned down

- **One setup that installs any of the four**: each app has its own version and goes on the PCs of its own department.
- **WiX 6 or 7**, which is free only below a yearly revenue and has no rollback for the database.

## Consequences

- A fix to the setup is made once, and gives every app a new version of its setup.
- A change to it is tested against a made-up app in seconds, and for real with each app's `Test-Setup.ps1`.
