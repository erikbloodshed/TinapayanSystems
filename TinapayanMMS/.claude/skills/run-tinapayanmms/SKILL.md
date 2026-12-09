---
name: run-tinapayanmms
description: Build, launch, run, drive and screenshot the TinapayanMMS app (its .NET MAUI Blazor Hybrid window), click through its screens (Items, Suppliers, Purchase Orders, Receiving, Requisitions, Returns, Stock Control, Reports, Settings) and check a UI change in the real app. Use when asked to run, start, launch, click through, screenshot or verify the app, or to check a screen, the title bar or the Vim keys in its window.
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
Close any copy of the app the user has open first.

## Run (agent path)

```bash
dotnet build src/TinapayanMMS.Maui
P=.claude/skills/run-tinapayanmms/driver.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File $P launch                # start, wait for the first screen, shot "launch"
powershell -NoProfile -ExecutionPolicy Bypass -File $P go items/13 item      # open an address, then shot "item"
powershell -NoProfile -ExecutionPolicy Bypass -File $P click "text=Items"    # click what a Playwright selector finds
powershell -NoProfile -ExecutionPolicy Bypass -File $P type "Flour" typed    # type into what has the cursor, then shot
powershell -NoProfile -ExecutionPolicy Bypass -File $P press Escape          # a key
powershell -NoProfile -ExecutionPolicy Bypass -File $P eval "document.title" # run JavaScript in the page
powershell -NoProfile -ExecutionPolicy Bypass -File $P window frame          # the whole window, title bar and frame
powershell -NoProfile -ExecutionPolicy Bypass -File $P smoke                 # every screen and Settings' tabs (--quiet: failures only)
powershell -NoProfile -ExecutionPolicy Bypass -File $P file "C:\...\out.csv" ".data-table tr:nth-child(1) button:has-text('Export')"   # a Save or Open dialog, answered
powershell -NoProfile -ExecutionPolicy Bypass -File $P close                 # the title bar's Close
```

Addresses: `items`, `suppliers`, `purchase-orders`, `receiving`, `requisitions`, `returns`, `stock-control`, `reports`
(a record screen's record is `<screen>/<id>`), and `not-found`. Settings is a dialog over the screen
(`.settings-dialog.e-popup-open`), opened by the activity bar's gear (`button.activity-item[aria-label='Settings']`),
closed by its ✕ (`.settings-dialog .e-dlg-closeicon-btn`). The title bar's buttons are named: Lock, Back, Forward,
Minimize, Maximize, Close.

## Run (human path)

`dotnet run --project src/TinapayanMMS.Server` in one terminal, then `dotnet run --project src/TinapayanMMS.Maui`.

## Gotchas

- **It signs in as a test user** of the server it talks to when `TINAPAYANMMS_CHECK_USER` and `TINAPAYANMMS_CHECK_PASSWORD`
  are set (a Debug build only); otherwise it opens on the sign-in panel. Run MMS Server against a scratch database
  (`ConnectionStrings__Default`) for a check that writes.
- **The page's shot leaves out the window's frame and its title bar's caption**; `window` captures them.
- **A minimized window doesn't draw**: clicks and shots time out, though `eval` still works.
