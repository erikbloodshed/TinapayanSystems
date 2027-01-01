# 0006. A .NET MAUI Blazor Hybrid window

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0017, with the window a client of MMS Server (ADR 0002) and
accounts (ADR 0004) where TinapayanRMS has none.

## Context

The business's apps are .NET MAUI Blazor Hybrid windows on Windows, built on the same pieces: the screens Blazor components
with Syncfusion's (ADR 0007) over screen states of the app's own (ADR 0011). MMS is used on the same PCs by the same
people, and is built from the same pieces.

## Decision

- **The app is a .NET MAUI Blazor Hybrid window on Windows**: the screens are Blazor components drawn by WebView2,
  running in the app's process beside the screen states.
- **The screens are one Razor class library** (`TinapayanMMS.Components`, `net11.0`), and the window only hosts it
  (`TinapayanMMS.Maui`: the page, the web view, the window, and what only a window can do, behind `IAppWindow`,
  `IFileDialogs` and `IPagePrinter`).
- **The window is chromeless**: the page draws the title bar, and Windows takes the gaps between its buttons as the
  caption, as TinapayanRMS's window does.
- **Windows only.** Every PC in the business runs Windows.

## Consequences

- TinapayanRMS's window, title bar, shared components, Vim keys and printing are copied and renamed, not written again.
- Focus, typing, printing and the title bar show only in the window; bUnit can't, so a screen is checked in the window
  before it's done (ADR 0014).

## Rejected

- **A web app served by MMS Server.** Printing, files and the keyboard work as the business knows them only in the window,
  and the siblings' components and their tests come with it.
- **WPF**, as TinapayanHub is. The siblings moved off it, and their components can't be shared with it.
