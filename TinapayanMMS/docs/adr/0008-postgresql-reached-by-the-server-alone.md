# 0008. PostgreSQL 19, reached by the server alone

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0014, with MMS Server the only thing that connects (ADR 0002).

## Context

The shop's apps keep their data in PostgreSQL 19, one server on the office PC holding each app's database. TinapayanRMS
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

- One database server for the shop's apps, and one way of using it.
- Only the server's PC needs PostgreSQL's tools.

## Rejected

- **A database per PC, synchronised.** Stock is one count; two copies of it would disagree.
- **SQLite on the server.** One writer at a time, and none of PostgreSQL's locks that the stock relies on (ADR 0022).
