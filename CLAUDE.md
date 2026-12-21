# CLAUDE.md

This repository holds the shop's four apps, one folder each: TinapayanRMS (recipes and costing), TinapayanBMS (production),
TinapayanSMS (sales orders) and TinapayanMMS (raw-materials stores). **Each app's own `CLAUDE.md` and `PLAN.md` are the guide
for work in its folder.** This file covers only what's above them.

## What's shared

- **`Shared/`** holds the code two or more apps use, as projects named `Tinapayan.Shared.*` with their tests
  (docs/adr/0001-shared-core.md). It never references an app or names one in code: what differs is passed in, or implemented
  by the app. Code goes in only when at least two apps use it and it means the same in each.
- **Copied code that isn't in `Shared/` yet is still one piece of work**: a fix to a file the other apps have too goes into
  each of them in the same change.
- **Build settings**: `Directory.Build.props`, `Directory.Packages.props` (every package's version), `global.json`,
  `.editorconfig`, `.globalconfig` and `BannedSymbols.txt` are here, for every project. No app has a copy.
- **Decisions about more than one app** are records in `docs/adr/`; an app's own stay in its `docs/adr/`.
- **What the apps' screens share is described once**, in `docs/developer-manual.md` (docs/adr/0014-one-manual-for-what-the-apps-share.md):
  the screens' state, the shared components, `LineGrid`, the Vim keys, the theme, Syncfusion and their tests. A change to
  what it describes updates it in the same change; an app's own developer manual keeps what's the app's.
- **Settings is one dialog** (docs/adr/0013-settings-in-groups.md), but for TinapayanBMS's: five groups in one order, a page a subject, one
  Save at its foot. An app lists its own pages in `Pages/Settings/SettingsPages.cs`.
- **The apps' setup is one program**, `Tinapayan.Shared.Setup` (docs/adr/0003-one-setup.md): an app's `installer/` only says
  what the app is. Its administrator's scripts are in `Shared/installer/scripts`, told the same by the app's
  `installer/app.psd1`; an app's own `scripts/` call them.
- **One file installs them all** (docs/adr/0012-one-file-for-all-the-apps.md): `scripts/Build-AllSetup.ps1` builds each app's
  setup and the one that carries them, into `artifacts/installer/`; `scripts/Test-AllSetup.ps1` tries it on test copies (an
  administrator's terminal). `installer/apps.json` lists the apps, in the order they're installed.

## Checks

- **Before every push: `scripts/Check-BeforePush.ps1`** (`-List` says which apps and why). It runs the tests the commits can
  affect in each app they reach (docs/adr/0010-a-quick-check-before-a-push.md). A change under `Shared/` or to a build setting
  reaches all four. `-Full` makes GitHub's whole check here.
- **GitHub makes the whole check after the push**, and of each pull request, the apps side by side (`.github/workflows/ci.yml`,
  docs/adr/0009-ci-in-parallel.md): rebuilt with warnings as errors, no missing migration, every test. **Look at its answer
  after a push: a run that fails is fixed before anything else is pushed.** What it checks is `scripts/Check-App.ps1`: change
  it there, not in the workflow.
- **While developing**: `scripts/Test-Changed.ps1 <App>` and `scripts/Watch-Tests.ps1 <App> <Project>`, or the app's own
  `scripts/`, which call them for it.
- **A screen's change, seen as it's saved**: `scripts/Watch-App.ps1 <App>` runs the app's window under `dotnet watch`; a
  saved `.razor`, C# or CSS file shows in it within seconds, by hot reload. It runs on a working copy of the app's dev
  database (`<database>_watch`, kept; `-Fresh` makes it again), as installing an app makes the dev one read-only
  (docs/adr/0004), and TinapayanMMS's with its own MMS Server on port 5293, beside the installed one.
- **Never run two suites of one app at once**: they reset the same test databases.
- **An app's version counts its commits and the shared ones** (`scripts/AppCommits.ps1`), so a change to `Shared/` gives all
  four a new version to install.

## Conventions

- Every text file is LF (`.gitattributes`).
- Changes go straight to `main`, one structural change at a time, a structural one reviewed with `/code-review` first. Push only
  when asked.
