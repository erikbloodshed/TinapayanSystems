# 0028. A master reset: everything back as on the day MMS was installed, but the administrator who asks

**Status:** Accepted, 2026-12-10, the owner: "add a master reset feature that can reset all settings and clears data
(like factory reset settings)". Asked what it clears, the owner chose everything but the account of the administrator
who runs it.

## Context

MMS starts empty: the first PC to connect makes its administrator, and the business types or imports its units, items,
suppliers and opening stock. A business trying MMS out, or one that starts over after a trial, wants that empty start again
without reinstalling PostgreSQL or MMS Server: every record, form and stock level gone, every setting at its default.
Posted forms never change (ADR 0024), so nothing in the app can clear them one at a time.

## Decision

- **Settings → Server gains Master Reset**, an administrator's alone, beside the backups. It asks for **RESET** typed in
  capitals and the administrator's own password again, then resets: `IMasterReset` over `POST /api/v1/server/reset`.
- **MMS Server backs the database up first** (`before-reset`, as Backups lists), and resets nothing if the backup fails.
  That backup is how a reset is undone: `scripts/Setup-Database.ps1 -Backup` restores it as a new database. The backup
  and the reset run in one unit of work, which holds the writes' lock (ADR 0022's transactions) from before the backup
  to the reset's commit: a save another PC makes meanwhile waits, so it's in the backup or lands after the reset (where
  it's refused if it names a record that's gone), never lost between them.
- **Everything is emptied in one transaction but the accounts' tables**, which keep the administrator who asked, their
  rights and the sign-in they asked from. Every other user and sign-in goes: other windows lock at their next step and
  only that administrator can sign in. The Warehouse, which a new database starts with, is put back. Settings go back to
  their defaults because their rows go: each reads its default while it has none.
- **The tables come from the EF model** (`DatabaseReset`): a table added later is emptied with the rest without a change
  here. Those nothing kept points at are truncated together; one a kept row points at (the administrator's default
  location) has that link cleared and is emptied by DELETE after.
- **Ids aren't restarted.** A tab another PC remembers finds its record gone rather than a new one under its id. Form
  numbers start again at 0001, their series being emptied with the rest.
- **The window that reset loads its page afresh**, as after a restore, with a notice naming the backup, told through
  `ResetAnnouncer` to the window's layout rather than to Settings → Server, which may have been left while it ran. Every
  change area is published, so other open screens read again.

## Consequences

- One click and two typed boxes stand between an administrator and an empty MMS, behind the backup taken first. The
  backups are on the server's PC, so an administrator who resets can undo it only there.
- The accounts' tables are named in `DatabaseReset`; a table a kept row must point at (a required link) would stop a
  reset with an error rather than leave the row behind. The tests empty every table the app fills and check each.
- A seed added by a later migration must be put back in `DatabaseReset` too: the compiled model doesn't carry seed data.

## Rejected

- **Everything, users included, the next PC making the first administrator**: every window, the resetting one too,
  signs out, and whoever connects first becomes the administrator. The owner chose to keep the account that resets.
- **Stock and forms only, or a tick for each part**: a half-reset leaves items pointing at suppliers and units that a
  trial typed in; the owner asked for a factory reset.
- **Dropping and re-creating the database**: MMS Server's role would need the right to create databases, and every
  connection would have to be cut; a transaction on the tables needs neither.
- **Restarting the ids**: a pinned tab on another PC would open whatever new record took its record's id.
