---
name: run-tinapayanbms
description: Build, launch, run, drive and screenshot the TinapayanBMS app (its .NET MAUI Blazor Hybrid window) on the secondary monitor, click through its screens (Prepare, Plan, Packs, Mixes, Groups, Settings) and check a UI change in the real app without writing to the dev database. Use when asked to run, start, launch, click through, screenshot or verify the app, or to check a screen, the title bar, Sync or the Vim keys in its window.
---

# Run TinapayanBMS

A .NET MAUI Blazor Hybrid window (`src/TinapayanBMS.Maui`, its screens in `src/TinapayanBMS.Components`) over the
local PostgreSQL dev database `tinapayanbms`, reading its recipes from TinapayanRMS's Recipe API. It's driven by
`.claude/skills/run-tinapayanbms/driver.ps1`, TinapayanRMS's driver: it starts the app with WebView2's remote debugging
on (port 9223, so a check of TinapayanRMS on 9222 can run beside it), moves the window to the secondary monitor, and
drives its page through `driver.js` (Node's `playwright-core`, installed on first use into
`%LOCALAPPDATA%\TinapayanBMS\dev\playwright`). Clicks, keys and shots go to the page, not to the mouse or the screen, so
nothing the user has open is touched. Captures go to `%TEMP%\tinapayanbms-shots\<name>.png`: read each one, it's how you
see what an action did. Paths here are relative to the repo root.

**The dev database holds the shop's packs. Never record packs, use, discard, save, delete, move or restore anything
unless the user asked for it, and never set or change the password there.** Every start syncs the copy of RMS's recipes
(the `recipe_*` tables), as the app always does, and takes the day's automatic backup into
`%ProgramData%\TinapayanBMS\Backups` when none was taken today; a build with a new migration applies it as it opens,
after a Before-update backup there. Those are the writes a check makes. The user's `view-state.json` is kept aside as
`launch` starts a copy and put back by `close` once it has gone, so Settings → Recipe API and Keyboard can be tried;
`restore` puts it back for a window closed some other way.

## Prerequisites

- The .NET MAUI workload (`maui-windows`), Node.js, and the `SYNCFUSION_LICENSE_KEY` user environment variable
  (compiled into the build; without it the window shows Syncfusion's licence notice).
- PostgreSQL 19 running, with the `tinapayanbms` database (see CLAUDE.md).
- For anything that reads recipes afresh, TinapayanRMS's Recipe API running: `dotnet run --project
  src/TinapayanRMS.RecipeApi` in `../TinapayanRMS` (run it in the background), or the installed copy. Check it with
  `curl http://localhost:5290/api/v1/status`. Without it the screens read the last copy, and the start says it couldn't
  sync.

Close any copy of the app the user has open first:

```bash
powershell -NoProfile -Command "Get-Process TinapayanBMS* -ErrorAction SilentlyContinue | Select-Object Id,ProcessName,Path"
```

## Build

```bash
dotnet build src/TinapayanBMS.Maui
```

## Run (agent path)

One command per call, from the repo root:

```bash
P=.claude/skills/run-tinapayanbms/driver.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File $P launch                       # start (unless running), move it to the secondary monitor, shot "launch"
powershell -NoProfile -ExecutionPolicy Bypass -File $P go settings/recipe-api api   # open an address, then shot "api"
powershell -NoProfile -ExecutionPolicy Bypass -File $P click "button[aria-label='Sync']" synced   # click what a Playwright selector finds, then shot
powershell -NoProfile -ExecutionPolicy Bypass -File $P click "#rms-address"         # click with no shot
powershell -NoProfile -ExecutionPolicy Bypass -File $P type "http://office-pc:5290" typed   # type into what has the cursor, then shot
powershell -NoProfile -ExecutionPolicy Bypass -File $P press Escape                 # a key: Enter, Escape, Tab, Shift+Semicolon (:), Shift+Slash (?)
powershell -NoProfile -ExecutionPolicy Bypass -File $P eval "document.title"        # run JavaScript in the page, print the result
powershell -NoProfile -ExecutionPolicy Bypass -File $P shot now                     # the page
powershell -NoProfile -ExecutionPolicy Bypass -File $P window frame                 # the whole window, title bar and frame (PrintWindow)
powershell -NoProfile -ExecutionPolicy Bypass -File $P hit 900 20 1453 20           # Windows' hit test at window points: 2 caption, 1 client, 12 top edge
powershell -NoProfile -ExecutionPolicy Bypass -File $P smoke                        # every screen and Settings page (--quiet: failures only)
powershell -NoProfile -ExecutionPolicy Bypass -File $P close                        # the title bar's Close, then the view state put back
```

**`smoke` visits every address** and fails (exit 1) on the page's error bar, a screen's error panel, a red toast or an
error in the page's console (the favicon request aside). With the Recipe API stopped, the start's own "Couldn't sync"
toast is one. It saves nothing. As each record view comes with the port, it's added to `smoke`'s `recordScreens`, whose
first record it then opens too.

Addresses: `orders` (a record view: `orders/<id>` an order, `orders/new/<n>` a new one's tab), `standing-orders` (a record view too), `batch-sheets` (`batch-sheets/<id>` picks a sheet), `daily-checks`, `prepare`, `plan` (a record view: `plan/<id>` a saved plan, `plan/new/<n>` a new plan's tab), `packs` (`packs/<id>` picks a pack, by its number), `batches` (the Worked Out tab) and `batches/saved` (a record view: `batches/saved/<id>` a saved batch), `groups` (a record
view: `groups/<id>` opens a group in its tab or the preview tab, and `groups/new/<n>` shows a new group's tab), `mixes`
(a record view too: `mixes/<id>` opens a mix, by RMS's id),
`products` (a record view: `products/<id>` opens a product, by RMS's id), `settings` (`settings/recipe-api`, `settings/keyboard`, `settings/orders`, `settings/staff`, `settings/printing`, `settings/security`, `settings/database`, `settings/about`). Useful selectors: `text=<label>`, `button[aria-label='Sync']`
(the title bar's buttons are named: Sync, Lock, Back, Forward, Minimize, Maximize, Close), `.titlebar-sync` (when the copy was
made), `.activity-item[aria-label='Packs']` (the activity bar's icons, down the left edge, the only way between screens),
`#tree-group-<id>` (a group's row: a click opens the preview tab, a double-click a tab that stays, a second click on the
picked row renames it in place), `#tree-mix-<id>` and `#tree-role-<id>` (a mix's row, and its role's folder), `.mix-group tbody tr` (a
mix's lines, a table for each group; `#mix-move-grams` and `.move-strip button` for Move), `.pack-section tbody tr` (a pack's row;
`.pack-actions button` and `.pack-discard button` for Use, Use Batch, Put Back and Discard, `#pack-discard-reason`), `.record-tab` (a record view's tabs, classed `active`, `preview` and `dirty`;
`.record-tab-close` closes one),
`.e-toast-danger .e-toast-content` (a red toast's text), `.e-dialog .e-footer-content button:has-text('No')` (a dialog's
button), and the fields' ids (`eval "[...document.querySelectorAll('input[id]')].map(i => i.id)"`).

To find data worth looking at, query the dev database read-only, e.g. the groups:

```bash
"/c/Program Files/PostgreSQL/19/bin/psql.exe" -h localhost -U tinapayanbms -d "dbname=tinapayanbms options=-csearch_path=bms,public" -At -c "SELECT id, name, sort_order, use_by_hours FROM component_groups ORDER BY sort_order;"
```

Before you start, and again once the window has closed, check nothing was recorded or saved (the same both times):

```bash
"/c/Program Files/PostgreSQL/19/bin/psql.exe" -h localhost -U tinapayanbms -d "dbname=tinapayanbms options=-csearch_path=bms,public" -At -c "SELECT max(prepared_at) FROM prep_sessions; SELECT count(*), max(saved_at) FROM saved_plans; SELECT count(*) FROM packs;"
```

## Run (human path)

`dotnet run --project src/TinapayanBMS.Maui` opens the window on the monitor the mouse is on.

## Test

```bash
dotnet test --solution TinapayanBMS.slnx
```

## Gotchas

- **It starts signed in.** `launch` sets `TINAPAYANBMS_SIGNED_IN=1`, which a Debug build honours: no sign-in panel and
  no auto-lock, since a check can't know the user's password. To check the panel itself, set `TINAPAYANBMS_SIGN_IN=1`
  and run against a copy of the dev database (`ConnectionStrings__Default=Host=localhost;Database=<copy>;Username=tinapayanbms`),
  never the user's: setting a password there would lock them out. Don't click **Lock** on the dev database either way:
  with no password set there, the panel offers to set one. A Release copy (`TINAPAYANBMS_EXE`) always asks.
- **The page's shot leaves out the window's frame and its title bar's caption**; `window` captures them. Shots of the
  page are of the page as drawn, popups and dialogs included.
- **A load takes a moment.** An action's shot waits 1.2 s, but the first visit to a screen after a start (a Debug build
  compiling as it goes) can take longer, and a sync with RMS stopped takes a few seconds to fail. Shoot again before
  deciding nothing happened, or `eval` for what should be there.
- **The user may minimize the window** when it opens. A minimized web view doesn't draw, so clicks and shots wait and
  time out, though `eval` still works. Leave it minimized: check the page through `eval`, clicking from script
  (`element.click()`), and close it with `WM_CLOSE` (PowerShell: `(Get-Process TinapayanBMS.Maui).CloseMainWindow()`),
  then `restore`.
- **`launch` reuses a copy it started**, and refuses one started without the debugging port (a `dotnet run`, or the
  user's): close that first.
- **`close` asks, as the user's Close does.** With unsaved changes the window asks Save, Don't Save (No) or Cancel and
  stays: shot, then click No. Never Yes.
- **`smoke` fails its first step with the Recipe API stopped**: the sync's red toast counts as a failure. Run the API
  from `../TinapayanRMS` first (`dotnet run --project src/TinapayanRMS.RecipeApi`, from PowerShell), and stop it after.
- **Edits stay in their tab.** Another record, New or another screen asks nothing and leaves an edit where it was: close
  the tab (`.record-tab.dirty .record-tab-close`) and answer No, so nothing is left to save by accident. On the dev database
  never press Save, Delete or Enter in a row's name box: try those on a copy.
- **Vim keys**: with them on (the title bar shows NORMAL), letters typed while no field has the cursor are commands, `:`
  opens the command line (`press Shift+Semicolon`, then `type packs`, `press Enter`) and `?` the cheat sheet. Click a
  field before `type`.

## Troubleshooting

- **`launch` throws "Not built"**: run the build above.
- **`launch` times out**: the app may have failed as it started; read `%LocalAppData%\TinapayanBMS\Maui\logs\`.
- **Every start says it couldn't sync**: the Recipe API isn't running, or Settings → Recipe API has another address.
- **A click times out**: the selector found nothing showing; `shot` to see the page, `eval` to look for the element. If
  the shot times out too, the window is minimized (see Gotchas).
- **`close` says it's still open**: the window is asking about unsaved changes; `shot`, then click No.
