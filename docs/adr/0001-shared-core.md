# 0001. One shared core for the four apps, managed from the repository's root

Accepted 2026-12-12.

## Why

The four apps were brought into one repository, but what they have in common was still copied into each: 145 source files
compared across all four, about 17,000 lines a copy. A fix reached another app only when someone carried it over by hand.
TinapayanRMS closed its backups folder to other Windows users on 2026-12-04, and TinapayanBMS's and TinapayanSMS's stayed open
until 2026-12-12.

## Decision

- **Four apps stay**, each with its own screens, domain, database model, migrations and setup.
- **What two or more of them use, meaning the same in each, goes into `Shared/`**, as projects named `Tinapayan.Shared.*` with
  their tests, taken from TinapayanRMS's copy, the newest, with what the others added.
- **A shared project never references an app, nor names one in code.** What differs is passed in, or implemented by the app.
- **These stay in the apps**: Domain, the DbContext, migrations and compiled models, the screens, `ServiceRegistration`, what's
  printed, the links between screens, sign-in, the APIs' contracts and ports. Files of the same name that aren't the same code
  (`Products*`) stay too. So does `PrintRules`: it words each app's own paper sizes, which are Domain's.
- **The build settings and the scripts that don't depend on the app are at the root**, with no copy in an app.
- **An app's version counts the commits to `Shared/` and to the root's build files as well as its own**, so a shared fix gives
  every app a version Windows will install over the last.
- **The check before a push runs for every app a change reaches** (`scripts/Check-BeforePush.ps1`), as there's no CI.

## Turned down

- **One app with four parts**: MMS is client and server, the others open the database themselves, and each is used by a
  different department (the user, 2026-12-11).
- **Shared code as NuGet packages**: a version to publish and bump in each app for every fix, with one developer and one
  repository.

## Consequences

- A change to `Shared/` is tested against four apps, which takes the PC longer.
- The architecture tests that look for an app's rules in its assemblies have to look in the shared ones too.
