# 0001. Record architecture decisions

**Status:** Accepted, 2026-12-08.

## Context

TinapayanMMS starts from TinapayanRMS's conventions, which record each decision about how the app is built in
`docs/adr/`, and from TinapayanHub's features, which it records nowhere but its PLAN.md. MMS also departs from both in
places: it's a client of a server where its siblings open their own database, and each person signs in where they have
one password. A reader needs to find why it's built as it is without reading three repositories' histories.

TinapayanRMS's own records say an accepted record is never edited, and two of them carry dated amendments all the same.
The rule should say what it means.

## Decision

Decisions about the architecture are recorded in `docs/adr/`, one file each, numbered (`NNNN-kebab-title.md`), with
**Status**, **Context**, **Decision**, **Consequences** and **Rejected**, and listed in `docs/adr/README.md`. PLAN.md and
the developer manual describe what the records decided, and link to them for why.

- **A record is written before** a change that adds a project, a layer, a framework or a library the code is built
  around, changes a rule another record set, or adds a new kind of gate (ADR 0013).
- **An accepted record isn't rewritten.** A narrow change that keeps its decision, such as a version moved on, is a
  dated `## Amendment, YYYY-MM-DD` section at its end, and its status says so. A decision reversed or replaced is a new
  record that supersedes it, and the old record's status names the new one.
- **A record inherited from TinapayanRMS or TinapayanHub says so in its status**, and names the record or section it
  came from in words, never by a link: CI checks out this repository alone, and `DocPathsTests` checks every link.

## Consequences

- A structural change starts as a record, so it's argued before it's built.
- The build plan's log (`docs/plan/build-plan.md`) stays the history of what changed and when; the records hold why.
- One more file to write for a structural change. A change inside the rules the records set needs none.

## Rejected

- **Keep decisions in PLAN.md only**, as TinapayanHub, TinapayanBMS and TinapayanSMS do. PLAN.md describes the present,
  so a decision's reasons and its rejected alternatives are rewritten away as the app changes.
- **Never amend a record.** TinapayanRMS's rule, which its own records didn't keep: a version bump or a widened limit
  would need a new record superseding one that still stands.
