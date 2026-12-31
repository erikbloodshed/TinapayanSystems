# 0008. One stylesheet for what the apps share

Accepted 2026-12-13.

## Why

Step 10 of the plan ADR 0001 began. Once the four apps were on one theme and one set of components, their stylesheets were the
same rules four times: 375 of them, with 13 that differed. A change to a button's height or a tree's row was made in four files.

## Decision

- **`Tinapayan.Shared.Components/wwwroot/base.css`** has the theme's colours but for the accent, the controls' measures and the
  styles of the shared components and of what two or more apps draw alike. Each app's page links it after Syncfusion's theme
  and before the app's own.
- **An app's `app.css` has its accent** (Sapphire, Blue, Teal, Mauve: every shade the theme writes out, and `--accent-row` and
  `--accent-chip`, which the shared rules use) **and its own screens' styles**, with its other files in `css/`.
- **A class two apps use for two things stays in the apps** (an order's lines, a report), even where one's rule could be shared.
- **`print.css` stays in the apps**: what each prints is its own.

## Turned down

- **Deriving an accent's shades in CSS** (`color-mix`): they'd be worked out by each web view rather than chosen, and the ones in
  use were checked by eye.

## Consequences

- A change to the look is made once. An app's accent is one block at the top of its own file.
- A rule an app puts in its own file comes after the shared one, so it wins over one as specific: that's how it differs.
- The surfaces are white cards on a light grey page since 2026-12-31, in every app ([ADR 0019](0019-white-cards-on-a-light-grey-page.md)).
