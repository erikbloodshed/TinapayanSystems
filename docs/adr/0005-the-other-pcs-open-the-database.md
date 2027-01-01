# 0005. The business's other PCs open the one database over its network

Accepted 2026-12-12. Follows [0002](0002-one-database-a-section-an-app.md) and
[0004](0004-the-data-moves-into-one-database.md). TinapayanRMS has it first; TinapayanBMS and TinapayanSMS get it with their
setups. TinapayanMMS doesn't: its workstations reach MMS Server, and only that reaches the database.

## Why

TinapayanRMS, TinapayanBMS and TinapayanSMS are each used on more than one PC, on the same data. TinapayanBMS and TinapayanSMS had a
script for it (`Setup-Network.ps1`) that let their role in unencrypted, and TinapayanRMS had nothing. PostgreSQL's own setup listens
on every address, unencrypted, and lets nobody in from outside the PC.

## Decision

- **One PC holds the database. Setup asks, on a first install, where it is**: on this PC, on this PC with the others let in, or on
  another PC. The first can be changed later, by running setup again: let the other PCs in, or keep them out.
- **Each app is let in by its own setup, and only its own role** (`LetOtherPcsInStep`): two lines of `pg_hba.conf`, `hostssl all
  <role> samenet scram-sha-256`, and the same from `fe80::/10`: PostgreSQL on Windows takes `samenet` for its IPv4 subnets alone, and
  Windows often finds a PC of the same network by its IPv6 address first. So `postgres`, the APIs' read-only roles and `tinapayanmms` stay on the PC itself, and an app's role opens its
  own section alone, from there as from here.
- **Always encrypted.** Setup makes PostgreSQL a certificate of its own (`tinapayan.crt`) where encryption is off; one the business set up
  is kept. `hostssl` refuses a connection that isn't encrypted, and the app and PostgreSQL's tools ask for one (`sslmode=require`).
- **The other PC is known by the password, not its certificate**: `channel_binding=require`. SCRAM with channel binding proves to each
  side that the other has the password's record, over that very connection, so a PC that took the server's name on the network learns
  nothing it could sign in with. Nobody has a certificate to hand around, or to renew.
- **Windows' firewall lets PostgreSQL's port in from the local subnet on private networks**, by one rule for all the apps ("Tinapayan
  PostgreSQL"), taken away with the last app's line.
- **A PC that opens another's gets PostgreSQL's command-line tools alone**, which the app's backups run. Setup checks the name and the
  password there before anything changes, keeps the password for the Windows user, and does nothing to the data: no API, no section, no
  move. `installation.ini` gets `[Database] Server=`, and the app's registry key `DatabaseServer`.
- **The app brings the data up to date as it opens there**, as where setup left it to the app, so the PC that holds the database is
  updated first, and every other PC straight after: an older version refuses data a newer one has updated. It never makes anything there:
  a database with nothing of the app's in it is refused from another PC, as a section made from there would keep the first PC's update
  from moving the data in.
- **The PC that holds the database isn't updated while the app is open on the others** (`PostgresCheck.OpenOnAsync`, from
  `pg_stat_activity`), as a failed update puts the data back as it was copied. An app that's open but idle may have no connection, so
  setup says to close it there too.
- **A PC that held the database and now opens another's is closed to the others**, by the install that changes it, so nobody goes on
  saving in the copy left there.
- **The app's password is the whole of what another PC needs.** Setup offers to show it on the PC that holds the database. An app whose
  Windows user has none asks for it in its sign-in, and says so where the PC doesn't answer, or doesn't let others in.

## Turned down

- **A server of each app's own between them, as TinapayanMMS has.** The three apps talk to the database, and would each need an API for
  every save.
- **Checking the server's certificate** (`verify-full`): a certificate to copy to each PC and renew, for what channel binding already
  proves.
- **A role for each PC**: the password would be kept on each PC all the same, and the apps' own sign-in says who may use them.

## Consequences

- Anyone who has an app's password can read and change that app's data from any PC on the business's network. It's in the `pgpass.conf` of
  the Windows users who run the app, and nowhere else.
- The business's network has to be **private** in Windows on the PC that holds the database, or its firewall rule doesn't count.
- A PostgreSQL that listened on the PC alone is restarted as the others are let in, which ends every app's connections.
- An uninstall leaves the others let in: they may still use the data. Installing again closes it, unless the others are chosen to be let
  in again.

## How it's checked

- `OtherPcsTests` (TinapayanRMS's Setup.Tests), on a PostgreSQL server of the tests' own whose `pg_hba.conf` lets nobody but `postgres`
  in: a role let in signs in encrypted, and not otherwise; another app's, and `tinapayanmms`, don't; closing one app leaves the other;
  and the step failed and cut short at each point leaves PostgreSQL's settings and the firewall as they were.
- `NetworkRulesTests`, `SetupFlowTests` and `InstallPlanTests` (Shared.Setup.Tests): the names taken, what each refusal says to do, what's
  asked and planned on each kind of PC, and IT's switches.
- For real, from a second PC, by an administrator: encrypted (`pg_stat_ssl`), and TinapayanMMS's role refused.
