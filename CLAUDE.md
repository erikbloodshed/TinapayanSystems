# CLAUDE.md

This repository holds the business's four apps, one folder each: TinapayanRMS (recipes and costing), TinapayanBMS (production),
TinapayanSMS (sales orders) and TinapayanMMS (raw-materials stores). **Each app's own `CLAUDE.md` and `PLAN.md` are the guide
for work in its folder.** This file covers only what's above them.

## What's shared

- **`Shared/`** holds the code two or more apps use, as projects named `Tinapayan.Shared.*` with their tests
  (docs/adr/0001-shared-core.md). It never references an app or names one in code: what differs is passed in, or implemented
  by the app. Code goes in only when at least two apps use it and it means the same in each.
- **Copied code that isn't in `Shared/` yet is still one piece of work**: a fix to a file the other apps have too goes into
  each of them in the same change.
- **Build settings**: `Directory.Build.props`, `Directory.Packages.props` (every package's version), `global.json`,
  `.editorconfig`, `.globalconfig` and `BannedSymbols.txt` are here, for every project. No app has a copy. `Shared/build/` holds the
  step that makes an app's Syncfusion theme, for its Components project to import (docs/adr/0018-only-the-styles-an-app-can-use.md).
- **Decisions about more than one app** are records in `docs/adr/`; an app's own stay in its `docs/adr/`.
- **What the apps' screens share is described once**, in `docs/developer-manual.md` (docs/adr/0014-one-manual-for-what-the-apps-share.md):
  the screens' state, the shared components, `LineGrid`, the Vim keys, the theme, Syncfusion and their tests. A change to
  what it describes updates it in the same change; an app's own developer manual keeps what's the app's.
- **Settings is one dialog** (docs/adr/0013-settings-in-groups.md, 0024-settings-entries-with-tabs.md), but for TinapayanBMS's: an entry a
  subject, its pages as tabs, one Save at a page's foot. An app lists its own pages in `Pages/Settings/SettingsPages.cs`.
- **The apps' setup is one program**, `Tinapayan.Shared.Setup` (docs/adr/0003-one-setup.md): an app's `installer/` only says
  what the app is. Its administrator's scripts are in `Shared/installer/scripts`, told the same by the app's
  `installer/app.psd1`; an app's own `scripts/` call them.
- **One file installs them all** (docs/adr/0012-one-file-for-all-the-apps.md): `scripts/Build-AllSetup.ps1` builds each app's
  setup and the one that carries them, into `artifacts/installer/`; `scripts/Test-AllSetup.ps1` tries it on test copies (an
  administrator's terminal). `installer/apps.json` lists the apps, in the order they're installed.

## Checks

- **Run the repository's scripts with `pwsh`**, never `powershell` from Git Bash: Windows PowerShell 5.1 started there can't
  find `Get-FileHash`, so the scripts look broken when they aren't. The business PCs' scripts say `powershell` on purpose.
- **Before every push: `scripts/Check-BeforePush.ps1`** (`-List` says which apps and why). It runs the tests the commits can
  affect in each app they reach (docs/adr/0010-a-quick-check-before-a-push.md). A change under `Shared/` or to a build setting
  reaches all four. `-Full` makes GitHub's whole check here.
- **GitHub makes the whole check after the push**, and of each pull request, the apps side by side (`.github/workflows/ci.yml`,
  docs/adr/0009-ci-in-parallel.md): rebuilt with warnings as errors, no missing migration, every test. **Look at its answer
  after a push: a run that fails is fixed before anything else is pushed.** What it checks is `scripts/Check-App.ps1`: change
  it there, not in the workflow. **Nothing waits for a run**: work goes on meanwhile, and `main` isn't protected. The
  repository is public on purpose, so the runs are free.
- **While developing**: `scripts/Test-Changed.ps1 <App>` and `scripts/Watch-Tests.ps1 <App> <Project>`, or the app's own
  `scripts/`, which call them for it.
- **A screen's change, seen as it's saved**: `scripts/Watch-App.ps1 <App>` runs the app's window under `dotnet watch`; a
  saved `.razor`, C# or CSS file shows in it within seconds, by hot reload. It runs on a working copy of the app's dev
  database (`<database>_watch`, kept; `-Fresh` makes it again), as installing an app makes the dev one read-only
  (docs/adr/0004), and TinapayanMMS's with its own MMS Server on port 5293, beside the installed one.
- **Never run two suites of one app at once**: they reset the same test databases.
- **A window check needs the app closed**: close an open copy without asking (`CloseMainWindow`, then `Kill` if it won't
  go) and say so in the report. Never stop or restart the installed `TinapayanMMSServer` service for one.
- **An app's version counts its commits and the shared ones** (`scripts/AppCommits.ps1`), so a change to `Shared/` gives all
  four a new version to install.

## Conventions

- **Text on a screen is compact, as in a desktop business application** (docs/adr/0015-the-screens-dont-explain-themselves.md): labels and
  buttons of 1 to 3 words, no captions that explain, a tooltip only for a limit, unit, default or consequence the label can't say, and
  messages that say what happened. The explanation goes in the user manual. One term for one thing in every app.
- **Formal business wording** (docs/adr/0021-formal-business-wording.md): "the business", never "the shop"; no contractions in what the
  user reads. Its table says which term to use, and `WordingTests` keeps to it.
- Every text file is LF (`.gitattributes`).
- Changes go straight to `main`, one structural change at a time.
- **Every finished change, small or structural, is reviewed and then committed, without asking**: it's rebuilt with
  `--no-incremental -warnaserror`, its affected tests pass, and it's looked at in the window where it shows; then
  `/code-review medium`, its findings fixed, and a commit of the change's own files only.
- **Push only when asked, and never install an app unasked**: what's installed on the business's PC is the live system.
- **Leave TinapayanBMS alone unless asked**: it's in early development and its owner plans its changes. Its files, settings
  and installed copy stay as they are.
