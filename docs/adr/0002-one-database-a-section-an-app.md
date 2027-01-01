# 0002. One database for the business, a section of it for each app

Accepted 2026-12-12. Replaces, for all four apps, a database each (TinapayanRMS's ADR 0014 and TinapayanMMS's ADR 0008 say
which, and stay true of the rest). How the data gets there is [0004](0004-the-data-moves-into-one-database.md)'s.

## Why

Each app kept a database of its own on one PostgreSQL server, in the schema every PostgreSQL database starts with, `public`.
The owner wants one database for the business, and TinapayanRMS, TinapayanBMS and TinapayanSMS on several PCs. One database all
four write to in one place would tie each app's updates, backups and restores to the others'. PostgreSQL's schemas give one
database with a place in it for each app.

## Decision

- **An app's section is a PostgreSQL schema**: `rms`, `bms`, `sms` and `mms`, the DbContext's `Section`. It holds the app's
  tables, its collation and EF Core's record of its updates.
- **A connection names its section as its Search Path** (`DatabaseSections.In`), and nothing else does: no entity, migration,
  model or query names a schema, so none had to change. A statement run outside the app names it on its own connection
  (`psql -d "dbname=... options=-csearch_path=rms"`).
- **A database from before the sections is taken in as the app opens it**: backed up, then its `public` schema renamed to the
  section in one transaction (`DatabaseSections.TakeInAsync`). So is an old backup, in its scratch database. A version from
  before this one refuses a database that's been taken in, and changes nothing.
- **Two copies of an app opening such a database take turns**, and one that finds the app's tables in both places refuses the
  database. `dotnet ef database update` refuses one no app has taken in yet (`EarlierTablesGuard`), as it would fill an empty
  section beside the data. The read-only servers read the tables where they were until an app has opened it.
- **`Undo-Update.ps1` and `Remove-TinapayanRMS.ps1` still work on a whole database**, so they refuse one that holds another
  app's section, until they work on a section too (with the setups: 0004).
- **A backup is of the app's section alone** (`pg_dump --schema`), and the file says which. A restore is checked and brought up
  to date in a scratch database, brought across beside the app's section, and the two change names in one transaction. The
  other apps' sections, and every connection of theirs, are untouched, and a restore cut short at any point leaves the data as
  it was. Before, a restore renamed the whole database, which would have put every app out of it.
- **Each app keeps its own role, which owns its section and no other**, and the others' are closed to it.
- **The apps don't read each other's sections.** They exchange data through the Recipe API and the Sales Order API, as before:
  a table changed in one app can't break another.
- **The business's database is named `tinapayan`.** The apps' settings name it, and each app's data moves into it, with the setup
  that makes it (the setups' own step, next): making a database several roles share takes PostgreSQL's administrator, as
  whichever app made it would own the others' place. Until then each app's section is in its own database.

## What it costs

- A restore writes the data once more, to bring it across: a few seconds at the business's size.
- A table named without its section on a connection that names none isn't found. The tests' fixtures and the scripts name it.
- Advisory locks are the database's, not a section's, so no two apps may use one key: each key is made from its app's initials
  or what it locks.

## How it's checked

Each app's `DatabaseBackupsTests` and `DatabaseUpdaterTests` (TinapayanMMS's, `DatabaseUpdaterTests`), on databases of their
own: a restore beside another section whose connection stays open and whose rows stay, one that meets a save that never ends, an
old backup and an old database taken in, and what a restore cut short left behind.
