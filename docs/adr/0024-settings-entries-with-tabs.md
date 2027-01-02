# 0024. Settings' pages are tabs of fewer entries, on one white sheet

Accepted 2027-01-02, the owner: "the ui layout of settings is not good. is there a better way to organize the look of settings
dialog? let's plan it", then, of a mock-up beside what there was, "Let's do this, I like the new settings dialog layout."

## Why

The list had every page, all alike: sixteen in TinapayanRMS and eighteen in TinapayanMMS, a page of one tick (Keyboard) beside
Costing. The five groups' names took five lines more, and pages used together (Backups and Databases) were read one by one.
Each page was white cards on grey, its boxes at the left of a wide empty card, over a Save and a Discard that were nearly always
grey.

## Decision

- **The list has an entry a subject**, with an icon: eight in TinapayanRMS and in TinapayanMMS. Its pages are **tabs** at the top of
  the page. An entry with one page listed has that page's name and no tabs, so TinapayanSMS, with seven pages, has seven.
- **An entry is a `SettingsGroup`**, a name and an icon. The ones more than one app has are in the shared project (Company, Lists,
  Personal or Keyboard, Connections, Password and Lock, Data, About), and an app adds its own (Costing; Stock and Purchasing and Users;
  Sales and Dates and Printing). The order is the app's `SettingsPages.All`, which follows the shared ones' order.
- **A page is what it was**: a component of its own, with its own Save and Discard, asked about before it's left, for another tab as
  for another entry. The Menu, a banner and a record's button still open one by itself.
- **Search lists pages**, not entries: under a page's name is what was found on it, or the entry it's a tab of.
- **The Vim keys' `gt` and `gT` go through every page**, tab by tab: the dialog has a hidden button each way for them, as the tabs of
  an entry not showing aren't on the page.
- **A page is one white sheet**: no cards, but a heading over rows with a thin line between them, a row's name at the left and its box
  at the right, in a column of 640px. Only a table has the whole width, and the dialog is
  1,088px wide, where it was 1,120: what TinapayanRMS's Monthly Costs, the widest table, needs.
- **Save and Discard show only while there's something to save**, or a save is under way: a change, the company's name while none has
  been kept, **Save and Test**. Out of sight, the bar is collapsed rather than taken away (`nothing-to-save`): Ctrl+S looks for its
  Save before it leaves the box with the cursor, and leaving it can be what tells the page of the change.
- **Who a page is for is said only where it isn't everyone**: "Only you…" and "This computer".
- **A page has one main button, its Save.** A password is changed in a dialog of its own (the shared `Prompts`, which the window
  locking closes), and under Backups the buttons for the file picked are under the list, those that need none over it.

## Consequences

- This replaces the five groups of [ADR 0013](0013-settings-in-groups.md); what it says of the one dialog, its Save, its search and the
  page that clears data stands.
- The look is the dialog's (`.settings-dialog` in `base.css`): TinapayanBMS's Settings, a screen of its own, keeps its cards.
- A list (Units of Measure, say) is one click further from inside Settings. The Menu has most of them by name.
- "Settings → Printing" in a message or a manual names the page, whichever entry it's in.
