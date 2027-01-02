# 0013. Settings in the same groups in every app

Accepted 2026-12-14, the owner: "Proposed a more professional way to organized the settings", then, of the proposal, "yes, but add
notes to BMS so that it will be a future work there."

**The five groups are now entries with tabs: [ADR 0024](0024-settings-entries-with-tabs.md), 2027-01-02. The rest stands.**

## Why

Each app listed its tabs in the order they had come: TinapayanRMS had fourteen, with the connection to another app between two
lists. Some tabs held several subjects (TinapayanMMS's Server had six, from its certificate to the master reset), and what empties
the database was at the foot of Backups. What was typed on Printing or Costing Defaults and not saved went without a word as
another tab was picked. And the dialog was three copies of one file.

## Decision

- **One dialog for the apps, in `Tinapayan.Shared.Components/Settings`**: `SettingsDialog` over `SettingsSections`. An app hands it
  its pages (`SettingsPages.All`, each a `SettingsPage`) with `AddSettingsDialog`, and has nothing else of it.
- **Five groups, in one order** (`SettingsGroup`): **Business**, **Lists**, **Personal**, **Connections**, **System**. A group with no
  page isn't shown. A page is one subject, and its name says it without the app's own words for things.
- **Every page has the same heading**: its name, a sentence, and who it's for (`SettingsReach`): everyone, the person, the Windows
  user on this PC, or the PC. What else it has to say is in a `MoreAbout`, out of the way until it's wanted.
- **One Save and one Discard, at the foot** (`SettingsSaveBar` over an `ISettingsForm`), usable while something has changed. A page
  of fields derives its state from `SettingsFormState`, which works out what has changed. What acts at once (Back Up Now, Change
  Password, a choice saved as it's picked) keeps its own button.
- **A page with changes is never left without asking**, however it's left: another page, the ✕, another address, or the window
  closing. Drawing a `SettingsSaveBar` is what has it asked about. The question is the records' own: Yes, No, Cancel.
- **Search** finds a page by its name, by what's on it (`SettingsPage.Holds`), then by its sentence.
- **What clears the app's data has a page of its own, in red** (`ClearsData`).
- **TinapayanBMS keeps its own Settings for now**: it's in early development and its owner has changes planned. Its PLAN.md says
  what taking this one up comes to.

## Consequences

- A new setting goes on the page its subject has, and its name in that page's `Holds`, or a search won't find it.
- A new page is a component and a line in the app's `SettingsPages`, which the app's `SettingsDialogTests` lists.
- Names changed: TinapayanRMS's Costing Defaults, Roles, MMS Server and Security are Costing, Recipe Roles, TinapayanMMS and
  Password and Lock; TinapayanSMS's Sales, Products and Security are Sales and Dates, Product Categories and Password and Lock;
  TinapayanMMS's Stores and Data are Stock and Purchasing and Import and Export, and its Server is five pages. The logs and the
  older records keep the names of their day.
