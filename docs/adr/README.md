# Architecture decisions about the business's four apps

One decision a file, numbered in order and never rewritten once accepted: a later one says what it replaces. An app's own
decisions are in its folder's `docs/adr/` (TinapayanRMS and TinapayanMMS have them).

| # | Decision | Status |
|---|---|---|
| [0001](0001-shared-core.md) | One shared core for the four apps, managed from the repository's root | Accepted 2026-12-12 |
| [0002](0002-one-database-a-section-an-app.md) | One database for the business, a section of it for each app | Accepted 2026-12-12; finished by 0004 |
| [0003](0003-one-setup.md) | One setup for the four apps | Accepted 2026-12-12; one file for them all besides, by 0012 |
| [0004](0004-the-data-moves-into-one-database.md) | Each app's data moves into the one database, and the old one is kept read-only | Accepted 2026-12-12 |
| [0005](0005-the-other-pcs-open-the-database.md) | The business's other PCs open the one database over its network | Accepted 2026-12-12 |
| [0006](0006-shared-screens.md) | What the apps' screens are built on, shared | Accepted 2026-12-13 |
| [0007](0007-shared-components.md) | The apps' components, page scripts and window, shared | Accepted 2026-12-13 |
| [0008](0008-one-stylesheet.md) | One stylesheet for what the apps share | Accepted 2026-12-13 |
| [0009](0009-ci-in-parallel.md) | CI on GitHub again, the apps side by side | Accepted 2026-12-13; its check on the PC replaced by 0010 |
| [0010](0010-a-quick-check-before-a-push.md) | Before a push, only what the change can affect | Accepted 2026-12-13 |
| [0011](0011-about.md) | Settings' About, the same in the four apps | Accepted 2026-12-14 |
| [0012](0012-one-file-for-all-the-apps.md) | One setup file for all the apps, beside each app's own | Accepted 2026-12-14 |
| [0013](0013-settings-in-groups.md) | Settings in the same groups in every app | Accepted 2026-12-14; its pages' sentence and `MoreAbout` replaced by 0015, its groups by 0024 |
| [0014](0014-one-manual-for-what-the-apps-share.md) | One developer manual for what the apps' screens share | Accepted 2026-12-22 |
| [0015](0015-the-screens-dont-explain-themselves.md) | The screens don't explain themselves | Accepted 2026-12-24; its "No order open." replaced by 0017 |
| [0016](0016-bootstrap-icons.md) | The apps' icons are Bootstrap Icons | Accepted 2026-12-26 |
| [0017](0017-a-new-form-while-nothing-is-open.md) | A new form while nothing is open | Accepted 2026-12-26 |
| [0018](0018-only-the-styles-an-app-can-use.md) | Only the styles an app can use | Accepted 2026-12-27 |
| [0019](0019-white-cards-on-a-light-grey-page.md) | White cards on a light grey page, in every app | Accepted 2026-12-31; its text's colours replaced by 0023 |
| [0020](0020-one-way-around-the-apps.md) | One way around the apps: the Menu and one strip of tabs | Accepted 2027-01-01 |
| [0021](0021-formal-business-wording.md) | Formal business wording: "the business", never "the shop" | Accepted 2027-01-01 |
| [0022](0022-the-company-has-a-page-of-its-own.md) | The company's name, address and logo have a Settings page of their own | Accepted 2027-01-01 |
| [0023](0023-darker-text.md) | Darker text: the theme's own grays, and white on a button in the accent | Accepted 2027-01-02 |
| [0024](0024-settings-entries-with-tabs.md) | Settings' pages are tabs of fewer entries, on one white sheet | Accepted 2027-01-02 |
