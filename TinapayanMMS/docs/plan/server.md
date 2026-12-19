# MMS Server

Part of [PLAN.md](../../PLAN.md), the project guide: MMS Server as it's designed. Why the app is client and server is
ADR 0002; the certificate, ADR 0003; accounts, ADR 0004; the live changes, ADR 0005; answering setup on the network,
ADR 0030.

## What it is

- **An ASP.NET Core app** (`TinapayanMMS.Server`): Kestrel on HTTPS only, port 5292, minimal-API endpoints under
  `/api/v1`, and the SignalR hub `/hubs/changes`. It runs as the Windows service `TinapayanMMSServer` once installed,
  starting with Windows; in development, as a console app (`dotnet run --project src/TinapayanMMS.Server`).
- **The only thing that connects to PostgreSQL** (ADR 0008), as the `tinapayanmms` role on localhost.
- **Its settings, certificate, log and the service's `pgpass.conf`** live in `%ProgramData%\TinapayanMMS\Server`,
  readable only by the service's account and Administrators. Its backups go beside that folder, to
  `%ProgramData%\TinapayanMMS\Backups`, kept the same way, as each is the whole database (ADR 0031). A server given
  its data folder (`--Server:DataFolder`, or `Server__DataFolder`) reads that folder's `server.json`, never the shop's,
  and keeps its backups beside it; one run by hand keeps them in the developer's `%LocalAppData%\TinapayanMMS\Backups`.
  `Backups:Folder` puts them anywhere else.

## Starting

1. It reads its settings, and the certificate (made at setup; in development, made on first run in the developer's
   `%LocalAppData%\TinapayanMMS\Server-dev`).
2. It brings the database up to date: on a database behind its migrations, a Before-update backup first, then the
   migrations; a database a newer server has updated is refused, and the server stops, saying so in its log. Setup does
   this first (`--update-database`, below), as Windows waits only about 30 seconds for a service to start, so the
   service finds nothing left to do.
3. It listens.

## The day's backup

The installed service takes a backup a day by itself (ADR 0037): `Backups/DailyBackups` runs a round (`BackupRounds`) once it
listens and every hour after. The second folder, what it took and what last went wrong are in `backups.json`, beside
`server.json`. `Backups:Daily` turns it on or off for a server run by hand, where it's off.

## The endpoints

- **`GET /status`** (no session): the app's name, its version, the API version, and whether the server has its first
  administrator yet.
- **`POST /api/v1/accounts/first-administrator`** (no session, only while there's no user) and
  **`POST /api/v1/accounts/sign-in`** (no session): a session token and the user with their rights. A refused sign-in
  takes as long and says the same, whichever was wrong.
- **`GET /api/v1/server/about`** (anyone signed in): the server's version, its PC with its Windows and .NET, and its database and
  PostgreSQL's version, for Settings' About (the repository's ADR 0011).
- **Everything else needs a session** (`Authorization: Bearer <token>`): one endpoint per use-case method, in
  `Endpoints/<Area>Endpoints.cs`, which reads the request record, calls the use case, and writes its result. The use case
  checks the rights (ADR 0004).
- **Failures** become status codes, as PLAN.md's "Client and Server" says, with the message in a body of
  `{ "error": "..." }`.

## Production's calls

TinapayanBMS's, with its key in `X-Api-Key` (ADR 0038; `ProductionEndpoints`, `IProductionDesk`). They take no session, and the
key opens nothing else. `{id}` is the sender's own, a GUID.

- **`GET /api/v1/production/status`**: the server's name and version, and the department the key asks for.
- **`GET /api/v1/production/stock?inDateOn=&besides=`**: each item in use linked to TinapayanRMS, with its stock on hand (`inDateOn` is still sent, and with no expiry every day has it all) and
  what requisitions partly released before haven't taken, the sender's own `besides` left out when it's given.
- **`PUT /api/v1/production/requisitions/{id}`**: refused (422) for a new id: MMS takes requisitions on the department's
  paper slip (ADR 0041). With the id of one filed before, it answers with that one.
- **`GET /api/v1/production/requisitions/{id}`**: where it is (one that waited for approval reads as a draft), why, and what was released (each line's lot number empty and its expiry none, kept for TinapayanBMS: ADR 0049).
- **`POST /api/v1/production/requisitions/{id}/cancel`**: cancelled before anything is released, closed short once something is.
- **`PUT /api/v1/production/returns/{id}`**: a draft return of what never arrived.

## The price list

TinapayanRMS's, with a key made for it in `X-Api-Key` (ADR 0039; `PriceListEndpoints`, `IPriceList`). It's read only, and the key opens
nothing else, as production's doesn't open this.

- **`GET /api/v1/prices/status`**: the server's name and version.
- **`GET /api/v1/prices/items`**: each item in use with its standard unit, what one weighs and how long it is (ADR 0040), and each supplier's pack, last price before discount and VAT,
  VAT rate (the supplier's taxing scheme's, ADR 0042), and the day the price was set.

## Sessions

- A sign-in makes a random 32-byte token, of which the server keeps only the SHA-256 hash, in `user_sessions`, with the
  user, the PC's name, when it started, when it was last seen and when it ends (the session hours in Settings → Sign-Ins).
- Each request moves its last-seen time on, at most once a minute. A session past its end, ended by an administrator, or
  whose user was made inactive, gives 401, and the app shows its sign-in panel.
- **A user is signed in once on each PC.** The app signs out as it ends (`SignOutAsAppEnds`, a hosted service of the
  app's, waiting at most 3 seconds), and a sign-in ends the same user's running sessions under the same PC name, which
  are an app's that ended without signing out. The same user on another PC keeps theirs.

## Live changes

- A use case publishes each change it commits (`IChangeFeed.Published(area, id)`); the server's feed sends it to every
  signed-in connection to `ChangesHub` as `Changed(area, id)`. It never sends the record.

## Who's there

- **The service answers setup's question on UDP port 5292** (`Discovery/DiscoveryResponder`, ADR 0030), so a
  workstation's setup lists it by its PC's name. The question is 256 bytes starting `TinapayanMMS?1`; the answer,
  `TinapayanMMS!1`, the PC's name and the HTTPS port, is smaller; anything else goes unanswered. Setup then checks the
  server at `/status` over HTTPS, which gives its version and certificate: the broadcast is never trusted.
- Run as anything but the service (`dotnet run`, the tests) it answers nothing, unless `Server:Discovery:Enabled` is
  true; `Server:Discovery:Port` and `Server:Discovery:Address` move it (the tests use 127.0.0.1 and a port of the
  system's choosing). A port another program holds is logged as a warning, and setup finds the server by its address.
- Windows Firewall lets UDP 5292 in from the local subnet on private networks, beside the TCP rule.

## Its three commands

- `TinapayanMMS.Server.exe --fingerprint` prints the certificate's fingerprint, making the certificate first if there's
  none, and stops.
- `TinapayanMMS.Server.exe --update-database` brings the database up to date as starting does (a Before-update backup
  first), prints the backup's path and each update applied, and stops; a database a newer server has updated stops it
  with exit code 1. Setup runs it, as an administrator and with the service stopped, before it starts the service
  (ADR 0031).
- These two take no value, and `ServerCommands` keeps them from .NET's command line, which would read the argument after
  one as its value and lose `--Server:DataFolder=`. A new command with no value goes there.
- Stopped as it starts (by Windows, as setup puts a failed install back), the server ends as if stopped a moment later
  (`ServerHost.RunAsync`), not with a crash, whose report would keep its files held a while longer.
- `TinapayanMMS.Server.exe --reset-password <user>` gives the user the password on its standard input's first line, makes
  them active again and ends their sign-ins (`Reset-Password.ps1`).

## Setting it up

`Setup-Server.ps1` (in `scripts`), run once as an administrator on the PC that holds PostgreSQL 19, sets MMS Server up
by hand: the `tinapayanmms` role and MMS's section of the database the shop's apps share, `tinapayan`, the service's `pgpass.conf` and its settings
(`%ProgramData%\TinapayanMMS\Server\server.json`, read after the installed `server.json`), the certificate and its
fingerprint, the firewall rules for port 5292 on the local subnet (TCP for HTTPS, UDP for setup's question), the backups
folder kept for the service and Administrators, and the service itself, started (but with `-NoStart`, which leaves it
for the database to be brought up to date first). Setup (`TinapayanMMS-Setup.exe`, ADR 0031) does the same itself on the
server's PC, as steps of its transaction, each put back if the install fails: it installs the ASP.NET Core Runtime 11
and PostgreSQL 19 where they're missing, makes the service, sets the server up (`SetUpServerStep`: `Setup-Database.ps1`
for the role and database, the postgres password read from where it's kept; `server.json`; the folders' protection; the
certificate; `ServerConfigured` and `ServerCertificateFingerprint` in `HKLM\Software\TinapayanMMS`, which tell a later
setup the server is set up, as it can't read the server's folder before it has an administrator's rights), copies
MMS's section of the database aside, brings it up to date (`--update-database`), starts the service, and checks it answers with its new
version before the install is kept.

- **The postgres password is asked at most once on a PC** (ADR 0029). One given to Setup-Server.ps1 is kept in
  `%ProgramData%\Tinapayan\Postgres\pgpass.conf`, the shop's apps' one place for it, for Administrators and SYSTEM alone
  (`PostgresPasswordKept` in `HKLM\Software\Tinapayan`; `TinapayanMMS\Postgres`, where it was kept before, is still
  read); where setup installs PostgreSQL, it makes the password and keeps it there before PostgreSQL is installed. The
  scripts read that file when they're given none. The service never reads it.
- **The `tinapayanmms` role's password** is made with the role. Where the role is there already, it's taken from the
  installing user's own `pgpass.conf` (a developer's PC), or else, run by the installer, the role gets a new one
  (`Setup-Database.ps1 -ResetUnknownRolePassword`), which the script says.
- **PostgreSQL's port** is 5432, its own, which `server.json`'s connection doesn't name (ADR 0008); `-PostgresPort`
  gives another to a server set up by hand. Setup reads the port an installed PostgreSQL 19 listens on from its data
  folder (`postmaster.pid`, else `postgresql.auto.conf` and `postgresql.conf`), never the registry's, which goes
  stale, and stops before it changes anything where it isn't 5432, or where something else holds 5432 and setup would
  install PostgreSQL there.

Run by hand, the script does the same, asking for what it needs.
