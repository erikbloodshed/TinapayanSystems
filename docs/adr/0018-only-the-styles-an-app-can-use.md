# 0018. Only the styles an app can use

Accepted 2026-12-27, the owner: "Can we improve the performance of loading styles and scripts loaded at startup, Radzen beats
Syncfusion to it."

## Why

An app's page linked Syncfusion's whole theme, `tailwind3-lite.css`: 5.2 MB, 22,444 rules, for every component Syncfusion makes, where
an app draws about a dozen. The window hands the page its files one after another, so that one held up the scripts behind it, which
Blazor's start waits for. The rest of a start is .NET's, MAUI's and the web view's.

## Decision

- **An app's build makes its page's theme of the package's**: the same rules, as written and in their order, without those that ask
  for a class nothing in the app's Syncfusion packages names, neither a component's own stylesheet, nor a script, nor the code. Nothing
  on a screen can have such a class, so the screens look as they did.
- **`Shared/build/SyncfusionTheme.targets` does it**, for an app whose Components project imports it: TinapayanRMS's and
  TinapayanMMS's. Their pages link `syncfusion.css`, served from `_content/<App>.Components/`, and none of the packages' own stylesheets
  is in the app any more.
- **There's no list to keep.** A package added or upgraded has the theme made again. It finds each component's own stylesheet by where the
  packages keep it, `styles/<component>/tailwind3.css` since 36.1.32 (`styles/tailwind3/<component>/` before), and the build stops when
  it finds none.
- **A rule stays whole or goes whole.** The browser drops a whole rule for one selector it can't read, so taking that selector out
  would bring to life a rule that never applied.
- This replaces, in TinapayanRMS's ADR 0018 and TinapayanMMS's ADR 0007, the page linking the lite file as it comes.

## Consequences

- The page's theme is 2.1 MB and 7,967 rules. On the developer's PC TinapayanRMS's sign-in comes up 0.2 s sooner, 2.45 s after the app is
  started rather than 2.65 (medians of 8 starts of each, in turn), and an installed copy has 28 MB and 570 files less.
- Seventy views of each app, its screens, tabs, dialogs and popups, were drawn under this theme and under the whole one, and came out
  the same to the pixel.
- A Syncfusion class put in an app's own markup has its styles only if one of the app's packages names it.
- `PageThemeTests`, in both apps, holds the theme made to the packages' own stylesheets, and to under half of the whole one.
- TinapayanSMS and TinapayanBMS, on hold, still link the whole theme, and leave every other stylesheet of the packages out: since 36.1.32 their
  names (`bootstrap5.3-dark.css`) stop Windows' resource indexer. Each takes the import, the link, what its Maui project leaves out
  and `PageThemeTests`.

## Turned down

- **The packages' own stylesheets, one a component**: they leave out some of what a component draws (the grid's never names its Excel
  filter), and come in another order than the theme's, by which some rules win.
- **The scripts in one file, or fetched ahead**: measured, and no sooner.
- **A theme made once and kept in the repository**: the repository is public and the file Syncfusion's, and an upgrade would leave it
  behind.
