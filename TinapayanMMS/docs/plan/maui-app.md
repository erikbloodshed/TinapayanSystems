# The app: .NET MAUI Blazor Hybrid

Part of [PLAN.md](../../PLAN.md), the project guide: the MMS app's window as it's designed. When each part came in is in
the [build plan](build-plan.md)'s dated log. Why it's a MAUI Blazor Hybrid window is ADR 0006; how it reaches the data,
ADR 0002 and [server.md](server.md).

## Where it comes from

The window, its title bar, the shared components, the Vim keys, printing and the run skill are
TinapayanRMS's (`../TinapayanRMS/docs/plan/maui-app.md` has their full design notes), copied and renamed. What MMS
changes is what lies behind them: the app holds no database, and signing in is a person's, not the PC's.

## The window

- **Chromeless**, as TinapayanRMS's: the page draws the title bar (the heading on the left; on the right the Vim keys'
  mode, Find and Lock, then Minimize, Maximize and Close), and
  Windows takes the gaps between its buttons as the caption. Anything clickable added to the bar must be a `button`,
  `a` or `input`, or it's taken as caption.
- **A row under it** (the shared `Workspace/WorkspaceBar.razor`, ADR 0056 and the repository's ADR 0020) with the Menu's button, Back, Forward and **the window's tabs**, as inFlow's
  (ADR 0058). A tab is a place: it shows a screen, has a record of its own there, and a history of its own. `WorkspaceState` has them, and each screen's
  state owns its forms and tells of them through `IWorkspaceView`. **Whatever opens a screen says how**: `OpenAsync` takes the tab showing, asking first
  about its changes (the Menu, Find, Home's shortcuts, a screen's button); `OpenBeside` adds a tab beside it (a record from inside a screen), as an `<a href>`
  does by itself. A record, or a screen that opens none, is in one tab, which is gone to. `StepHistoryAsync` is Back and Forward, wherever they're
  asked for: the web view keeps no history. A record screen with nothing open shows a new form (the repository's ADR 0017). Each tab has its
  module's icon and its screen's name (`MenuEntry.TabName`), the same whichever record it shows: the record's is in its tooltip. The + after
  them adds a Home (`home/2`). With more than fit, two buttons before it scroll them, which the page shows and works by itself (`scrollTabs`,
  `workspace-tabs.js`), and a twenty-first is refused (ADR 0059). A locked window hasn't got them. Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+W, Alt+Left
  and Alt+Right (`watchTabKeys`, there too) leave the field with the cursor first, as Ctrl+S does, and do nothing under a dialog, nor the
  first three under the Menu.
- **A form's buttons** are `Shared/FormToolbar.razor`'s, in one order on every form: the form gives the commands its step and the
  user's rights allow, and its own buttons as content, the one in the accent last.
- **The Menu**, as inFlow's (the shared `Workspace/MainMenu.razor`): one panel over the screen, from the row's button or F10, with
  the modules down its left, the one showing in the accent's tint, and its entries on the right (ADR 0066). It opens on the
  module of the screen showing. **What's in it is one list, `Layout/MenuModules.cs`**: an entry is a screen with the right it
  takes, or a page of Settings, and a module with none the user may see isn't shown. A new screen is a line there. An entry
  may do something in its screen too, on the screen's state: New, or a filter of its list (`FormsFilter`), which the list's card
  names above its table. Only the screen's own entry (`IsScreen`) names its tab. It took
  the place of an activity bar down the left edge, as Visual Studio Code's. The Vim keys' `gt` and `gT` go
  through the window's tabs.
- **Home is the first screen** (`Pages/Home.razor`, `HomeState`): shortcuts, the entries of `MenuModules` with `OnHome`, a
  card each; the items low on stock, with Reports' right; and the orders to receive, with Purchase Orders'. Low stock is read
  from the stock as kept, not from every movement, as every PC reads it each time stock moves. Find lists the screens too.
- **Each report is a screen of its own** (`reports/low-stock`), listed once in `ReportsState.Reports`; only the one showing is
  read. `reports` alone goes to the first. Purchase Order Status shows the open orders and, of the rest, those ordered
  between two days. Every report's table is a `LineGrid` (`ReportTable`), as a form's lines are, with empty rows to the card's
  foot, and draws only the rows in view: two years of orders drawn whole held the window for minutes.
- **No zoom and no drops from outside the window**, as TinapayanRMS's.
- **It opens at 1400×800**, centred on the monitor the mouse is on; laid out for 1,366 px.
- **Closing the window asks about unsaved changes**, then ends the process there and then.
- **One copy per PC** (`OneCopyPerPc`), as TinapayanRMS's.

## Signing in and the server

- **The window opens on the sign-in panel**: the user name and password, checked by MMS Server, which gives the app a
  session (ADR 0004). The panel names the server it's connected to.
- **The server's address** comes from `installation.ini` beside the app (the MSI's Server page writes it), or else the
  developer's `appsettings.json`. A PC with no pinned fingerprint shows the server's on its first connection, for an
  administrator to compare with the one `Setup-Server.ps1` printed; once accepted it's kept (ADR 0003).
- **The first app to connect to an empty server** asks for the administrator's account instead.
- **An idle window locks itself** after the server's auto-lock minutes, and asks for the same user's password again;
  Lock in the title bar locks it at once. A different user signs out and in.
- **A server that can't be reached** shows on the sign-in panel, and after that on each screen's load: "Can't reach MMS
  Server at office-pc. Check it's on, then try again." The app keeps trying to reconnect its live changes, however long it
  takes, and loads its screens again once it has (ADR 0005).
- **A server of another version** refuses the app (ADR 0002). The sign-in panel says it in the server's words, which name
  both versions, the PC to update and the setup to run there, with Try Again and no boxes to type in
  (`SignInStep.OtherVersion`). A panel open since before the update asks again before it signs anyone in. An app left open
  as the server is updated says it on its screens instead, at their next load or save, and what's typed stays there to be
  read. Locked, it still asks for its user's password, the server's words under the box, and opens to it.

## View state

- The window's own settings (the Vim keys, a list's columns, the last screen) are the Windows user's, in
  `%LocalAppData%\TinapayanMMS\Maui\view-state.json`, with the log and WebView2's folder beside it. Everything shared
  lives on the server.

## How it's built

As TinapayanRMS's (its "How it's built"): `MauiProgram` reads the compiled-in Syncfusion licence key, starts the log,
registers the app's services (`AddTinapayanMMS`, Components' `ServiceRegistration`), which put `TinapayanMMS.Client`'s
classes behind the use-case interfaces; `MainPage` hosts the `BlazorWebView`; `wwwroot/index.html` links the screens'
styles and scripts.

## Checking it in the window

The `run-tinapayanmms` skill (`.claude/skills/run-tinapayanmms/`), TinapayanRMS's driver renamed: it starts MMS Server
against a scratch database and the Debug app with WebView2's debugging port (9225), signed in as a test administrator
(`TINAPAYANMMS_SIGNED_IN=1`, which a Release build ignores), and drives the page with `playwright-core`.
