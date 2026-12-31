# 0020. One way around the apps: the Menu and one strip of tabs

Accepted 2027-01-01, the owner: "MMS navigation and tabs is now the standard for this codebase. Let's implement it in RMS."

## Why

TinapayanMMS replaced its bar of icons with a Menu, and the strip of tabs inside each record screen with one for the window
(its ADRs [0056](../../TinapayanMMS/docs/adr/0056-one-strip-of-tabs-for-the-window.md),
[0058](../../TinapayanMMS/docs/adr/0058-a-pick-takes-the-tab-showing.md) and
[0059](../../TinapayanMMS/docs/adr/0059-twenty-tabs-scrolled-by-buttons.md)). The other apps kept both, so the same click opened a
preview tab in one app and took the tab showing in another. 0056 kept the code in its app until a second one wanted it.

## Decision

- **Every app is gone around as TinapayanMMS is.** A row under the title bar has the Menu's button, Back, Forward and the window's
  tabs. A tab is a place with a history of its own. What's picked takes the tab showing, and asks first about unsaved changes; only the + and
  a link from inside a screen add one, up to twenty. A tab has its screen's name, and its tooltip the record's.
- **The app opens on Home**: shortcuts, then what's waiting to be done in that app.
- **The code is in `Tinapayan.Shared.Components`, in `Workspace/`**, with its scripts, styles and tests. It's the three ADRs' code,
  moved. They stay the record of how it works and what was turned down.
- **An app gives it a list, its modules** (`AddWorkspace`), and its record views (`AddRecordView`). What only some users may do is a
  question the entry asks (`MenuEntry.IsAllowed`), as rights are an app's: only TinapayanMMS has them.
- **The modules are named by the app's work**, General first and Settings last, in every app.
- **TinapayanRMS follows now. TinapayanSMS and TinapayanBMS follow when their own work starts again**; until then they keep the
  activity bar and `RecordTabStrip`, which stay in `Shared/` for them.

## Turned down

- **A copy of the code in TinapayanRMS**: 1,500 lines of it, the half that waits for a slow window being what took longest to get right.
- **A setting that keeps the old way**: two ways to test on every screen.

## Consequences

- A change to the Menu or the tabs reaches each app that has them, and gives all four a new version.
- Once no app has them, the activity bar's styles, `RecordTabStrip` and `RecordViewState`'s preview tab can go.
