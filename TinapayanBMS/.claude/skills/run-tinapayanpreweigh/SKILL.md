---
name: run-tinapayanpreweigh
description: Build, launch, run, drive and screenshot the TinapayanPreweigh WPF desktop app on the secondary monitor, click through its screens and Settings dialog, and check a UI change in the real app without writing to the dev database. Use when asked to run, start, launch, click through, screenshot or verify the app, or to check that a view's bindings work.
---

# Run TinapayanPreweigh

A Windows WPF app (`src/TinapayanPreweigh.UI`) over the local PostgreSQL dev database `tinapayanpreweigh`, reading its
recipes from TinapayanRMS's Recipe API. It's driven by `.claude/skills/run-tinapayanpreweigh/driver.ps1`, a PowerShell
script (adapted from TinapayanRMS's) that places the window on the secondary monitor, clicks at window coordinates,
types, and captures the window or the whole monitor to `%TEMP%\tinapayanpreweigh-shots\`. Read each capture: it's how
you see what the click did. Paths here are relative to the repo root.

**The dev database holds the shop's packs. Never record packs, use, discard or delete anything unless the user asked
for it.** Saving Settings only writes this Windows user's settings file, but put back what was there before you finish.

## Prerequisites

- The `SYNCFUSION_LICENSE_KEY` user environment variable (the build compiles it in; without it the app won't start).
- PostgreSQL 18 running, with the `tinapayanpreweigh` database (see CLAUDE.md).
- For anything that reads recipes, TinapayanRMS's Recipe API running: `dotnet run --project src/TinapayanRMS.RecipeApi`
  in `../TinapayanRMS`, or the installed copy. Check it with `curl http://localhost:5290/api/v1/status`.

Close any copy of the app the user has open first:

```bash
powershell -NoProfile -Command "Get-Process TinapayanPreweigh* -ErrorAction SilentlyContinue | Select-Object Id,ProcessName,MainWindowTitle"
```

## Build

```bash
dotnet build src/TinapayanPreweigh.UI
```

## Run (agent path)

One command per call, from the repo root:

```bash
P=.claude/skills/run-tinapayanpreweigh/driver.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File $P launch               # start (unless running), maximize on the secondary monitor, shot "launch"
powershell -NoProfile -ExecutionPolicy Bypass -File $P tab Packs packs      # click a main tab by its title, then shot "packs"
powershell -NoProfile -ExecutionPolicy Bypass -File $P click 184 207 picked # real click at window x,y (pixels of a shot), then shot
powershell -NoProfile -ExecutionPolicy Bypass -File $P screen dialog        # capture the whole monitor: popups and dialogs show
powershell -NoProfile -ExecutionPolicy Bypass -File $P type "Pandesal" search   # SendKeys into the focused control, then shot
powershell -NoProfile -ExecutionPolicy Bypass -File $P rect                 # the window's screen rectangle
powershell -NoProfile -ExecutionPolicy Bypass -File $P close                # CloseMainWindow; says so if it's still open
```

Then read the PNG it printed (`%TEMP%\tinapayanpreweigh-shots\<name>.png`). Take coordinates from the latest shot: the
window is maximized at the monitor's origin, so a shot's pixel is the click's coordinate.

Before you finish, check nothing was recorded (the newest session should predate yours):

```bash
"/c/Program Files/PostgreSQL/18/bin/psql.exe" -h localhost -U tinapayanpreweigh -d tinapayanpreweigh -At -c "SELECT max(prepared_at) FROM prep_sessions;"
```

## Run (human path)

`dotnet run --project src/TinapayanPreweigh.UI` opens the window on whichever monitor Windows picks, and holds the
terminal until it's closed.

## Gotchas

- **The tests never load a view.** A wrong `{Binding}` path fails silently at runtime (a blank field, a dead button), so
  a ViewModel or XAML change is only checked once a shot shows the field filled.
- **Popups and dialogs aren't in a window shot.** `shot` uses PrintWindow on the main window, which leaves out drop-downs
  and the Settings dialog. Use `screen`.
- **A click can only take focus.** With a toast showing, the first click on a button may just move focus. Shoot after
  each click and click again if nothing changed.
- **Coordinates are physical pixels.** The driver is per-monitor DPI aware.
- **Finding the main window:** its title is "TinapayanPreweigh", and `Process.MainWindowHandle` can be a hidden window;
  the driver looks for the `HwndWrapper[…]` window with that title.
- **Editing the driver:** PowerShell variable names are case-insensitive, so a local `$b` overwrites the `$B` argument.

## Troubleshooting

- **`launch` throws "not built"** - run the build above.
- **Every screen says it can't reach TinapayanRMS** - the Recipe API isn't running, or Settings has another address.
- **Nothing seems to happen after a click** - it was a focus click (click again), or it opened a dialog only `screen` shows.
