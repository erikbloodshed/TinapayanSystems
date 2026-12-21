# 0014. One developer manual for what the apps' screens share

Accepted 2026-12-22, the owner: "why it isn't it placed at the main docs, is see only adr folder in there", then, of moving the
shared parts of TinapayanRMS's developer manual to the repository's root, "yes do it."

## Why

The screens' machinery was TinapayanRMS's, and its developer manual described it. On 2026-12-13 the code went to `Shared/`
(0006, 0007, 0008), but the description stayed in RMS's manual, where nothing said a reader working on another app would find
it. The other apps' guides sent them there by name ("RMS's developer manual"), and what an app added to the shared code (MMS's
`LineGrid` columns, its sorting and its Excel) was written into RMS's manual.

## Decision

- **`docs/developer-manual.md` describes what the apps' screens share**: a screen's lifetime and thread, its page and parts, its
  state, loading, undo and Save; the shared components, the typing rules, `LineGrid`'s add rows and columns, the Vim keys, the
  theme's shared rules, Syncfusion, Excel; how a screen's state and a component are tested; and the common changes to them.
  Its examples are still mostly RMS's, where the pieces were made.
- **Each app's developer manual keeps what's its own** (its setup, solution, database, screens, printing, its own components and
  styles) and points to the shared one where it used to describe the shared code. RMS's keeps each moved section's heading with
  a link, so a link to it still lands, and the rest of what it says about the app.
- **A change to what it describes updates it** in the same change, as an app's change does its own manual.

## Consequences

- No app's `DocPathsTests` reads the root's documents, so the links in this one are checked by hand, as the root's other
  documents are.
- TinapayanBMS's guides still name RMS's manual's "The UI layer" (its owner plans that app; it was left as it is), which now
  points on to this one.
