# 0012. One setup file for all the apps, beside each app's own

Accepted 2026-12-14, the owner: "I need a single installer for all apps besides the per app install." Takes up what
[0003](0003-one-setup.md) turned down, "one setup that installs any of the four", as a second way in: each app's own setup stays.

## Why

A PC that has several of the apps was set up by as many files, in an order someone had to remember, each asking again where
the business's data is. An update of them all was the same round again.

## Decision

- **`TinapayanSystems-Setup-<version>.exe` carries each app's own setup, as it was built, and runs them one after another**
  in its window. What a PC has after it is what the apps' own setups leave: an entry for each app in Apps & features, its own
  version, its own copy of its setup to change or uninstall it with. Nothing is installed a second way.
- **It asks once**: which apps, and where the business's data is. On a PC with none of the apps all are chosen to begin with; on
  one with some, those it has a newer version of, as each PC has its own department's apps. An app's own setup then asks only
  what's left (whether the PC runs its API, its password on another PC), told by `--one-of-several` (`SetupFlow.Told`).
- **Each app is whole or put back; the run of them isn't one change.** An app that fails is put back by its own setup, those
  done before it stay, and the rest wait unless whoever installs says to go on. Undoing three good installs because the fourth
  failed would touch the business's data again for nothing.
- **The order is the list's** (`installer/apps.json`): TinapayanMMS, TinapayanRMS, TinapayanSMS, TinapayanBMS, so one that others
  read is there before them.
- **The program is `Tinapayan.Shared.Setup.All`, over `Tinapayan.Shared.Setup.Terminal`, and knows no app**: the list says what
  each is and what its setup is told. A test holds the list to the apps' own setups.
- **Its folder is `%ProgramData%\TinapayanSetup`**, the administrators' alone: its logs, and each app's setup while it runs.
- **Its version counts every commit** (`1.0.<commits>`), as any of them may change what it carries.

## Turned down

- **One setup with the four apps' files in it, and one transaction**: a second way to install each app, to keep the same as the
  first, and a rollback across four apps' data.
- **Uninstalling from it**: Apps & features does that, app by app.
- **An offline one**: each app's `-Offline` setup carries the same prerequisites, several hundred MB each. A PC with no internet
  takes the apps' own.

## Consequences

- It's the size of the four setups together, nearly 500 MB, as each app carries its own Windows App SDK.
- A new app is added to the business's list, and its setup takes `--one-of-several`.
- `scripts/Build-AllSetup.ps1` builds it, the apps' own with it, and `scripts/Test-AllSetup.ps1` tries it on test copies.
