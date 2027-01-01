# 0007. Syncfusion's Blazor components, Tailwind 3.4 light, a Mauve accent

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0018, with an accent of MMS's own.

## Context

The business's apps draw their screens with Syncfusion's Blazor components on Syncfusion's Tailwind 3.4 light theme,
recoloured to Catppuccin Latte, each with an accent of its own so a glance tells them apart: TinapayanRMS Sapphire,
TinapayanSMS Teal, TinapayanBMS Sky.

## Decision

- **A Syncfusion Blazor component is used where one fits**, over a plain HTML control. Every Syncfusion package is at
  one version, `SyncfusionVersion` in `Directory.Packages.props`, TinapayanRMS's, so the apps upgrade together.
- **Where Syncfusion's don't fit, the app has its own**, TinapayanRMS's: `TextField` and `NumberField` (they keep their
  own text while focused), `PickField` (an `SfComboBox` bound by index), `LineGrid` (every cell of a typed table live at
  once), `FolderTree` and `MenuButton`.
- **The theme is Tailwind 3.4's lite file, light**, recoloured to Catppuccin Latte with a **Mauve** accent in
  `app.css`, on Fluent 2's measures.
- **The icons are Syncfusion's own**, drawn by `SfIcon`: a screen state names an icon by what it stands for
  (`AppIcon`), and `AppIcons` picks Syncfusion's for it.
- **The page loads the scripts of only the components the screens use** (`syncfusion.js`).
- **Syncfusion's telemetry is off**, and **the licence key is compiled in** from the `SYNCFUSION_LICENSE_KEY` user
  environment variable, which keeps it out of git; `dotnet publish` fails without it.

## Consequences

- MMS looks like its siblings, in its own colour.
- A component new to the screens is added to `syncfusion.js` too, or it fails in the window (`SyncfusionScriptsTests`).

## Rejected

- **Another accent of the siblings'.** The business runs several of the apps side by side.
- **Another component library.** The siblings' shared components are built on Syncfusion's.
