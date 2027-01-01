# 0026. The setup the business's apps share

**Status:** Accepted, 2026-12-12, the owner, with the plan to manage the business's four apps as one repository. The
repository's ADR 0003 (`../docs/adr/0003-one-setup.md`) decides it for the four; this one gives it its place here, and
supersedes ADR 0023 where that says the setup's rules are a project of this app's.

## Decision

- **`Setup.Core` is gone**: its rules, transaction and Windows steps are `Tinapayan.Shared.Setup`, and the terminal
  program's questions and run `Tinapayan.Shared.Setup.Terminal`, in `../Shared/src`.
- **`installer/TinapayanRMS.Setup` stays this app's exe**, and references the terminal project alone
  (`LayerTests.MayReference`). `TinapayanRMSApp` says what the app is: its names, its role, its old MSI's upgrade code and
  the Recipe API.
- **What ADR 0023 decided about how the setup works stands**: what it asks, its two phases, its journal and rollback, its
  switches and its exit codes. The postgres password it keeps is in `%ProgramData%\Tinapayan\Postgres` from now on, one
  place for the business's apps; where an earlier setup kept it is still read.
- `Setup.Tests` keeps what's this app's: setup's copy of the database's name rules against `DatabaseNameRules`, and the
  database's copy on `tinapayanrms_test_setup`. The rest is `Tinapayan.Shared.Setup.Tests`, on a made-up app.

## Consequences

- A name in `TinapayanRMSApp` is the installed copies' for good: changed, it would leave the old one behind on their PCs.
