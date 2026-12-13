# 0007. The apps' components, page scripts and window, shared

Accepted 2026-12-13.

## Why

Step 9 of the plan ADR 0001 began, over ADR 0006's shared states. The fields, tables, trees, dialogs and Vim keys the screens
are made of, the page's own scripts and the window's code were copied into each app: about 60 components and classes and 2,300
lines of script. TinapayanBMS's and TinapayanSMS's copies were months behind on what TinapayanRMS had put right.

## Decision

- **`Tinapayan.Shared.Components`** (a Razor class library) holds them: `Controls/`, `Vim/`, `App/` (what the window can do, the
  app's status, the close question) and `wwwroot/` (`app.js`, `vim.js`), served at `_content/Tinapayan.Shared.Components/`. Taken
  from TinapayanRMS's copy with what the others had added: a table's words when it's empty and a workbook's folding rows, a
  picker whose list closes at a whole name, a table's CSV.
- **`Tinapayan.Shared.Windows`** holds the window: its chrome, its page, one copy at a time, file dialogs, printing, and how the app
  starts and ends. Each app keeps its WinUI application, its `App` and `MauiProgram`.
- **What differs is given**: the app's name and what its unsaved changes are called (`AddSharedComponents`), its Vim commands
  (`VimKeysBase`, `VimCommandLine`), what makes its screens load again (`IScreenReloads`: a sync in one app, another PC's change in
  another), and its Settings dialog if it has one (`ISettingsDialog`).
- **`AppIcons` is shared too**, which supersedes ADR 0006's "each app still says which": where two apps drew one name with two icons,
  each icon has a name of its own, so no screen looks different.
- **Each app keeps its list of Syncfusion's scripts** (`syncfusion.js`), checked against what its components and the shared ones use.
- **Stays in the apps**: the layout, sign-in, what's printed, the links between screens, `ServiceRegistration`.

## Turned down

- **A Blazor layout shared by the four**: the title bars, the sign-ins and the banners differ in more than they share.

## Consequences

- A fix to typing, a picker, a drag or the window is made once. The page scripts' tests run once, not four times.
- TinapayanBMS's and TinapayanSMS's boxes work as TinapayanRMS's: a number worked out while its box has the cursor shows, and a
  name picker is settled as it's left. In TinapayanBMS, Ctrl+Z and Ctrl+Y leave the screen alone while a dialog is open over it.
