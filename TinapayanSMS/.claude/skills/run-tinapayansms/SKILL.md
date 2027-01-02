---
name: run-tinapayansms
description: Build, launch, run, drive and screenshot the TinapayanSMS app (its .NET MAUI Blazor Hybrid window) on the secondary monitor, click through its screens (Sales Orders, Customers, Products, Reports, Settings) and check a UI change in the real app without writing to the dev database. Use when asked to run, start, launch, click through, screenshot or verify the app, or to check a screen, the title bar or the Vim keys in its window.
---

# Run TinapayanSMS

A .NET MAUI Blazor Hybrid window (`src/TinapayanSMS.Maui`, its screens in `src/TinapayanSMS.Components`) over the
local PostgreSQL dev database `tinapayansms`. It's driven by `.claude/skills/run-tinapayansms/driver.ps1`, TinapayanRMS's
driver: it starts the app with WebView2's remote debugging on (port 9224, so a check of TinapayanRMS on 9222 and
TinapayanBMS on 9223 can run beside it), moves the window to the secondary monitor, and drives its page through
`driver.js` (Node's `playwright-core`, installed on first use into `%LOCALAPPDATA%\TinapayanSMS\dev\playwright`). Clicks,
keys and shots go to the page, not to the mouse or the screen, so nothing the user has open is touched. Captures go to
`%TEMP%\tinapayansms-shots\<name>.png`: read each one, it's how you see what an action did. Paths here are relative to
the repo root.

**The dev database holds the business's customers, products and sales orders. Never save, confirm, complete, cancel,
delete or restore anything unless the user asked for it, and never set or change the password there.** Every start
takes the day's automatic backup into `%ProgramData%\TinapayanSMS\Backups` when none was taken today; a build with a new
migration applies it as it opens, after a Before-update backup there. Those are the writes a check makes. The user's
`view-state.json` is kept aside as `launch` starts a copy and put back by `close` once it has gone, so Settings →
Keyboard can be tried; `restore` puts it back for a window closed some other way.

## Prerequisites

- The .NET MAUI workload (`maui-windows`), Node.js, and the `SYNCFUSION_LICENSE_KEY` user environment variable
  (compiled into the build; without it the window shows Syncfusion's licence notice).
- PostgreSQL 19 running, with the `tinapayansms` database (see CLAUDE.md).

Close any copy of the app the user has open first:

```bash
pwsh -NoProfile -Command "Get-Process TinapayanSMS* -ErrorAction SilentlyContinue | Select-Object Id,ProcessName,Path"
```

## Build

```bash
dotnet build src/TinapayanSMS.Maui
```

## Run (agent path)

One command per call, from the repo root:

```bash
P=.claude/skills/run-tinapayansms/driver.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File $P launch                             # start (unless running), move it to the secondary monitor, shot "launch"
pwsh -NoProfile -ExecutionPolicy Bypass -File $P go sales-orders orders             # open an address, then shot "orders"
pwsh -NoProfile -ExecutionPolicy Bypass -File $P click "#tree-record-1" picked         # click what a Playwright selector finds, then shot
pwsh -NoProfile -ExecutionPolicy Bypass -File $P click "#product-name"              # click with no shot
pwsh -NoProfile -ExecutionPolicy Bypass -File $P type "Pandesal" typed              # type into what has the cursor, then shot
pwsh -NoProfile -ExecutionPolicy Bypass -File $P press Escape                       # a key: Enter, Escape, Tab, Shift+Semicolon (:), Shift+Slash (?)
pwsh -NoProfile -ExecutionPolicy Bypass -File $P eval "document.title"              # run JavaScript in the page, print the result
pwsh -NoProfile -ExecutionPolicy Bypass -File $P shot now                           # the page
pwsh -NoProfile -ExecutionPolicy Bypass -File $P window frame                       # the whole window, title bar and frame (PrintWindow)
pwsh -NoProfile -ExecutionPolicy Bypass -File $P smoke                              # every screen and Settings' tabs (--quiet: failures only)
pwsh -NoProfile -ExecutionPolicy Bypass -File $P close                              # the title bar's Close, then the view state put back
```

**`smoke` visits every screen, then opens Settings and shows each of its tabs,** and fails (exit 1) on the page's error bar, a screen's error panel, a red toast or an
error in the page's console (the favicon request aside). It saves nothing. It opens the first record of each record
view in `recordScreens` too.

Addresses: `sales-orders` (a record view: `sales-orders/<id>` an order, `sales-orders/new/<n>` a new one's tab),
`customers` and `products` (record views the same), `reports` and `not-found`. Settings has no address: it's a dialog over the
screen (`.settings-dialog.e-popup-open`), opened by the activity bar's gear (`button.activity-item[aria-label='Settings']`,
clicked with `element.click()`), its entries `.settings-dialog .settings-tab` (the one shown `.active`), an entry's pages
`.settings-page-tab`, closed by its ✕
(`.settings-dialog .e-dlg-closeicon-btn`), not Escape. Useful selectors: `text=<label>`, the title bar's named
buttons (`button[aria-label='Find']`, Lock, Back, Forward, Minimize, Maximize, Close), `.activity-item[aria-label='Customers']`
(the activity bar's icons, down the left edge), `#tree-record-<id>` (a record's row in a list: a click opens the preview
tab, a double-click a tab that stays) and `#tree-folder-<key>` (a folder), `.record-tab` (a record view's tabs, classed
`active`, `preview` and `dirty`; `.record-tab-close` closes one), `.so-lines tr.add-row td:nth-child(2) input` (an order's add row: click, type a few letters of a product, pause for the list to filter, Enter, then Tab to its quantity), `.so-totals` (an order's totals), `.so-warnings`,
`.e-toast-danger .e-toast-content` (a red toast's text), `.e-dialog .e-footer-content button:has-text('No')` (a dialog's
button), and the fields' ids (`eval "[...document.querySelectorAll('input[id]')].map(i => i.id)"`).

To find data worth looking at, query the dev database read-only:

```bash
"/c/Program Files/PostgreSQL/19/bin/psql.exe" -h localhost -U tinapayansms -d tinapayansms -At -c "SELECT id, number, status, customer_name, total_amount FROM sales_orders ORDER BY id DESC LIMIT 10;"
```

Before you start, and again once the window has closed, check nothing was saved (the same both times):

```bash
"/c/Program Files/PostgreSQL/19/bin/psql.exe" -h localhost -U tinapayansms -d tinapayansms -At -c "SELECT count(*), max(changed_at) FROM sales_orders; SELECT count(*) FROM customers; SELECT count(*) FROM products;"
```

## Run (human path)

`dotnet run --project src/TinapayanSMS.Maui` opens the window on the monitor the mouse is on.

## Test

```bash
dotnet test --solution TinapayanSMS.slnx
```

## Gotchas

- **It starts signed in.** `launch` sets `TINAPAYANSMS_SIGNED_IN=1`, which a Debug build honours: no sign-in panel and
  no auto-lock, since a check can't know the user's password. To check the panel itself, set `TINAPAYANSMS_SIGN_IN=1`
  and run against a copy of the dev database (`ConnectionStrings__Default=Host=localhost;Database=<copy>;Username=tinapayansms`),
  never the user's. Don't click **Lock** on the dev database: with no password set there, the panel offers to set one.
- **To try saving**, run against a copy of the dev database (`CREATE DATABASE <copy> TEMPLATE tinapayansms`, with nothing
  connected to it), never the user's.
- **The page's shot leaves out the window's frame and its title bar's caption**; `window` captures them.
- **A load takes a moment.** An action's shot waits 1.2 s, but the first visit to a screen after a start can take
  longer. Shoot again before deciding nothing happened, or `eval` for what should be there.
- **The user may minimize the window** when it opens. A minimized web view doesn't draw, so clicks and shots time out,
  though `eval` still works: click from script (`element.click()`), and close it with `WM_CLOSE`, then `restore`.
- **`launch` reuses a copy it started**, and refuses one started without the debugging port: close that first.
- **`close` asks, as the user's Close does.** With unsaved changes the window asks Save, Don't Save (No) or Cancel and
  stays: shot, then click No. Never Yes.
- **Edits stay in their tab.** Close the tab (`.record-tab.dirty .record-tab-close`) and answer No, so nothing is left to
  save by accident.
- **Vim keys**: with them on (the title bar shows NORMAL), letters typed while no field has the cursor are commands, `:`
  opens the command line and `?` the cheat sheet. Click a field before `type`.

## Troubleshooting

- **`launch` throws "Not built"**: run the build above.
- **`launch` times out**: the app may have failed as it started; read `%LocalAppData%\TinapayanSMS\Maui\logs\`.
- **A click times out**: the selector found nothing showing; `shot` to see the page, `eval` to look for the element.
- **`close` says it's still open**: the window is asking about unsaved changes; `shot`, then click No.
