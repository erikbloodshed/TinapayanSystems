# 0015. The screens don't explain themselves

Accepted 2026-12-24, the owner: "There are too many redundant captions that are too obvious to the users right now that clutters
the user interface. [...] It makes the user seems dumb. This is the reason we have a user manual. Start with TinapayanRMS and
TinapayanMMS."

## Why

A caption had been added wherever something could be explained: what a report's columns mean, what a password box is for, what
to do with an empty table. Each was true, and together they stood between the user and the work, on screens used every day by
people who know them. The user manual says all of it already.

## Decision

- **A screen shows no text that explains it.** The labels, the buttons and the headings say what it does; the user manual says
  how it works. That's so for a caption under a heading, a page of Settings' sentence, a "More about this", what to do with an
  empty table, and how to use a tab with no record open.
- **Three kinds of caption stay**, each as short as it can be:
  - **a figure or a state** the screen shows nowhere else: "Pack cost 42.58 ÷ 6 products = 7.10 per unit", "No daily backup";
  - **why something is closed or refused**: the right it needs, a cancelled order;
  - **what can't be undone or seen again**, where it's done: Master Reset, a key shown once, a certificate to trust.
- **The wording is a compact business application's** (the owner, 2026-12-25: "adopt a compact enterprise UI writing style. [...]
  Every word in the UI must serve a purpose. If the meaning is already clear without it, remove it."):
  - **a label, a button, a heading**: 1 to 3 words, a noun or an action, never a sentence: "Footer Note", "Accept Certificate";
  - **a tooltip** only for what the label can't say: a limit, a unit, a default, a consequence. A few words, no full stop unless
    there are two: "Per unit, VAT included if vatable", "Not after goods are received". A button with a label has none otherwise;
  - **a button with only an icon** has its name for a tooltip, with its shortcut: "Undo (Ctrl+Z)". It's its accessible name too;
  - **a Save** says its key, whatever else its tooltip says: "Save (Ctrl+S)", "Ctrl+S" where it has a label (`SaveButton`);
  - **an empty table or pane**: "No requisitions." or "No order open.";
  - **a message** says what happened, and what's next only if someone else does it: "Password changed.";
  - **a question** says what's lost or can't be undone, and no more: "Stock is updated. This can't be undone.";
  - **why something is refused** stays, with the way out;
  - **one term for one thing** in all four apps: Select (not pick; Choose… is only for a file or folder), Revert, Copy to New, Insert key.
- **What a caption said goes in the user manual** in the same change, where it isn't there yet.
- **This replaces two lines of [0013](0013-settings-in-groups.md)**: a page of Settings is headed by its name and who it's for, with
  no sentence, and has no `MoreAbout`. The sentence stays in its `SettingsPage`, as the search still finds a page by it.

## Consequences

- Some 640 tooltips, 125 of them removed, and the labels, empty panes, questions and messages of the four apps were reworded so on
  2026-12-25. The user manuals say what was cut.
- TinapayanRMS and TinapayanMMS were done first, then TinapayanSMS and TinapayanBMS on 2026-12-25 (the owner: "do the same for
  TinapayanSMS and TinapayanBMS"). `MoreAbout` and `LineGrid`'s `EmptyText`, which nothing uses any more, are gone from `Shared/`.
- **TinapayanBMS's screens follow a food-safety procedure** (SOP-PRD-001). What its captions said of a step is in its user manual,
  and what matters as the step is done is the tooltip of the box or button it's done with: counting pre-weigh on the shelf and not
  from the cards, a scale out of tolerance, material to label HOLD, and that what a Count In falls short by is told to the warehouse.
