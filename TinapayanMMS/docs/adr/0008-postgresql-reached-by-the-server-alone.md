# 0008. PostgreSQL 19, reached by the server alone

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0014, with MMS Server the only thing that connects (ADR 0002).
Amended 2026-12-10 and 2026-12-11 (below), and 2026-12-12: MMS's tables are in a section of the database, `mms`
([the repository's ADR 0002](../../../docs/adr/0002-one-database-a-section-an-app.md)), which setup makes in `tinapayan`, the
one the business's apps share, and moves the data into from `tinapayanmms`
([its ADR 0004](../../../docs/adr/0004-the-data-moves-into-one-database.md)).

## Context

The business's apps keep their data in PostgreSQL 19, one server on the office PC holding each app's database. TinapayanRMS
set up how EF Core and Npgsql are used with it; MMS uses it the same way, from the server alone.

## Decision

- **PostgreSQL 19** (EDB's installer, service `postgresql-x64-19`, `localhost:5432`) holds the `tinapayanmms` database.
  MMS Server connects as the `tinapayanmms` role (`CREATEDB`, not a superuser), its password in the service's own
  `pgpass.conf` in `%ProgramData%\TinapayanMMS\Server`, so no connection string carries one. Developers' tools and the
  tests use their own Windows user's `pgpass.conf`, as TinapayanRMS's do.
- **PostgreSQL listens on localhost only.** No other PC connects to it.
- **EF Core on Npgsql, set up in one place** (`TinapayanMMSDbContext.Configure`): every table and column snake_case,
  `SetPostgresVersion(19, 0)`, a nondeterministic ICU collation (`case_insensitive`) on every text column so names
  compare without case, and every `DateTime` a `timestamp without time zone`, local time.
- **Writes go through EF Core and reads through Dapper** (`Columns.Of<T>`), as TinapayanRMS's do.
- **Backups are `pg_dump`'s custom format, run by the server**; a restore goes into a scratch database and is swapped
  in by renaming, so a failed restore never touches the data.

## Consequences

- One database server for the business's apps, and one way of using it.
- Only the server's PC needs PostgreSQL's tools.

## Amended 2026-12-10: setup installs PostgreSQL where it's missing

PostgreSQL 19 no longer has to be installed by hand on the server's PC. Setup (ADR 0029) installs it where it's missing,
with EDB's installer run unattended: the server, pgAdmin and the command-line tools (Stack Builder left out), on 5432
(below: on 5432 alone, since 2026-12-11). The postgres password is one setup makes, kept for the PC's administrators in
`%ProgramData%\Tinapayan\Postgres\pgpass.conf` (ADR 0034) and shown once at the end. PostgreSQL stays when TinapayanMMS
is uninstalled, and the data with it. Where PostgreSQL 19 is there already, setup uses it as it is.

## Amended 2026-12-11: PostgreSQL on 5432 alone

The owner: "the default should be port 5432, the official postgresql port, see tinapayanrms for details regarding this
port." PostgreSQL 19 is on 5432, its own port, on the server's PC, as TinapayanRMS has it (its ADR 0023), so the
business's apps share one PostgreSQL there. `server.json`'s connection names no port. Setup installs PostgreSQL there, and
checks a typed postgres password there. It reads the port an installed PostgreSQL 19 listens on from its data folder
(`postmaster.pid`'s fourth line, else `postgresql.auto.conf`'s port over `postgresql.conf`'s, else 5432), never from
the registry, which EDB's installer writes once and which goes stale. This PC's PostgreSQL 19 was installed on 5433
beside 18 and moved to 5432, and the registry still says 5433; setup took that for the port and failed to reach it. An
installed PostgreSQL 19 listening on another port, or something else holding 5432 where setup would install
PostgreSQL, stops setup before it changes anything, saying what to do (`PostgresPortRules`). Setup used to put
PostgreSQL on the first free port after 5432, and named it in `server.json`. That's dropped: one port for every app is
simpler to support than a port each PC remembers.

## Rejected

- **A database per PC, synchronised.** Stock is one count; two copies of it would disagree.
- **SQLite on the server.** One writer at a time, and none of PostgreSQL's locks that the stock relies on (ADR 0022).
