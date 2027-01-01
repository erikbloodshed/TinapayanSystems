---
name: run-tinapayanmms
description: Build, launch, run, drive and screenshot the TinapayanMMS app (its .NET MAUI Blazor Hybrid window), click through its screens (Items, Suppliers, Purchase Orders, Material Transfers, Returns, Stock Control, Reports, Settings) and check a UI change in the real app. Use when asked to run, start, launch, click through, screenshot or verify the app, or to check a screen, the title bar or the Vim keys in its window.
---

# Run TinapayanMMS

A .NET MAUI Blazor Hybrid window (`src/TinapayanMMS.Maui`, its screens in `src/TinapayanMMS.Components`), a client of
MMS Server (`src/TinapayanMMS.Server`, docs/adr/0002). TinapayanRMS's run skill, renamed: `driver.ps1` starts the app with
WebView2's remote debugging on (port 9225) and drives its page through `driver.js` (Node's `playwright-core`, installed on
first use into `%LOCALAPPDATA%\TinapayanMMS\dev\playwright`). Clicks, keys and shots go to the page, not to the mouse or
the screen. Captures go to `%TEMP%\tinapayanmms-shots\<name>.png`: read each one. Paths are relative to the repo root.

**Check against a server on a scratch database, never the dev one, when a check writes.**

## Prerequisites

The `maui-windows` workload, the `SYNCFUSION_LICENSE_KEY` user environment variable, Node.js, and PostgreSQL 19 running.
Close any copy of the app the user has open first: every copy shares the view state and the log. The installed MMS
Server service (`TinapayanMMSServer`, port 5292) stays as it is: never stop it for a check.

## Run (agent path)

```bash
dotnet build src/TinapayanMMS.Maui
P=.claude/skills/run-tinapayanmms/driver.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File $P launch                      # start, wait for the first screen, shot "launch"
pwsh -NoProfile -ExecutionPolicy Bypass -File $P go items/13 item            # open an address, then shot "item"
pwsh -NoProfile -ExecutionPolicy Bypass -File $P click "text=Items"          # click what a Playwright selector finds
pwsh -NoProfile -ExecutionPolicy Bypass -File $P type "Flour" typed          # type into what has the cursor, then shot
pwsh -NoProfile -ExecutionPolicy Bypass -File $P press Escape                # a key
pwsh -NoProfile -ExecutionPolicy Bypass -File $P eval "document.title"       # run JavaScript in the page
pwsh -NoProfile -ExecutionPolicy Bypass -File $P window frame                # the whole window, title bar and frame
pwsh -NoProfile -ExecutionPolicy Bypass -File $P smoke                       # every screen and Settings' tabs (--quiet: failures only)
pwsh -NoProfile -ExecutionPolicy Bypass -File $P file "C:\...\out.csv" ".data-table tr:nth-child(1) button:has-text('Export')"         # a Save or Open dialog, answered
pwsh -NoProfile -ExecutionPolicy Bypass -File $P close                       # the title bar's Close
```

Addresses: `home`, `items`, `suppliers`, `purchase-orders`, `material-transfers`, `returns`, `stock-control/wastage`, `reorder-stock`, `reports/low-stock` and the other reports
(a record screen's record is `<screen>/<id>`), and `not-found`. Settings is a dialog over the screen
(`.settings-dialog.e-popup-open`), opened by the Menu (`#main-menu-button`, then `.main-menu-module` and `.main-menu-entry` by their text),
closed by its ✕ (`.settings-dialog .e-dlg-closeicon-btn`). The title bar's buttons are named: Lock,
Minimize, Maximize, Close; Back and Forward are in the row under it, before the window's tabs (`.workspace-tabs .record-tab`).

## Run (human path)

`dotnet run --project src/TinapayanMMS.Server` in one terminal, then `dotnet run --project src/TinapayanMMS.Maui`.

## Gotchas

- **A check's server runs on port 5293**, beside the installed MMS Server on 5292: `scripts/Test-Window.ps1` does it all
  (scratch database, server, seed, app, smoke run). By hand, start the server with
  `Kestrel__Endpoints__Https__Url=https://localhost:5293` and `ConnectionStrings__Default` set to a scratch database, and
  the app with `Server__Address=https://localhost:5293` and `Server__Fingerprint` set to the scratch server's certificate
  (Test-Window's `Get-ServerFingerprint`); otherwise the Debug app asks the business's server on 5292, which refuses it as
  another version (docs/adr/0002).
- **It signs in as a test user** of the server it talks to when `TINAPAYANMMS_CHECK_USER` and `TINAPAYANMMS_CHECK_PASSWORD`
  are set (a Debug build only); otherwise it opens on the sign-in panel. Run MMS Server against a scratch database
  (`ConnectionStrings__Default`) for a check that writes.
- **The page's shot leaves out the window's frame and its title bar's caption**; `window` captures them.
- **A minimized window doesn't draw**: clicks and shots time out, though `eval` still works.
