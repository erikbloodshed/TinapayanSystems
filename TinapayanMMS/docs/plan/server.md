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
  its data folder (`--Server:DataFolder`, or `Server__DataFolder`) reads that folder's `server.json`, never the business's,
  and keeps its backups beside it; one run by hand keeps them in the developer's `%LocalAppData%\TinapayanMMS\Backups`.
  `Backups:Folder` puts them anywhere else: who may open that folder is for whoever chose it to set, as setup leaves it be.

## Starting

1. It reads its settings, and the certificate (made at setup; in development, made on first run in the developer's
   `%LocalAppData%\TinapayanMMS\Server-dev`).
2. It tells Windows it has started. Windows waits only about 30 seconds for that, and never starts again a service that
   ended before saying so.
3. It waits for PostgreSQL (`DatabaseBeforeServing`), trying every second for as long as it takes, and logs that it does.
   After a power cut PostgreSQL refuses everyone while it recovers, about 10 seconds here; until 2026-12-23 the server
   gave up on it and stayed stopped, with no backup taken either. Its service doesn't depend on PostgreSQL's: that one's
   name has its version in it, and Windows starts no service whose dependency is missing.
4. It brings the database up to date: on a database behind its migrations, a Before-update backup first, then the
   migrations. Setup does this first (`--update-database`, below), so the service finds nothing left to do. An update that
   fails, or a database a newer server has updated, stops the server, its log saying why, and it stays stopped: left to
   Windows, it would be started again every minute, to fail the same way after another backup.
5. It listens.

**Its log** is a file a day in that folder's `logs` (`ServerLogFile`), the last 31 kept. Until 2026-12-23 there was none, and
an installed server's own errors went nowhere: its account may not write to Windows' event log under its name. The
commands below write none. Setup reads why a start failed from it before it puts the install back (the shared `ServiceLog`).

## The day's backup

The installed service takes a backup a day by itself (ADR 0037): `Backups/DailyBackups` runs a round (`BackupRounds`) once it
listens and every hour after. The second folder, what it took and what last went wrong are in `backups.json`, beside
`server.json`. `Backups:Daily` turns it on or off for a server run by hand, where it's off.

## The endpoints

- **`GET /status`** (no session): the app's name, its version and the API version, for setup.
- **The app's endpoints answer only an app of the server's version** (`Sessions/AppVersionCheck`, ADR 0002). Each request
  says its app's in `X-App-Version`; any other is refused with a rule's 422, naming both versions and the PC to update,
  before the request is read or a session looked up. `EndpointMap` has them as one group, where a new area's go too;
  `/status`, production's, the price list's and the changes' line are outside it, and `ContractTests` lists them.
- **`GET /api/v1/accounts/sign-in-status`** (no session): whether the server has its first administrator yet. An app that
  says no version, made before they said it, is answered this and the sign-out alone.
- **`POST /api/v1/accounts/first-administrator`** (no session, only while there's no user) and
  **`POST /api/v1/accounts/sign-in`** (no session): a session token and the user with their rights. A refused sign-in
  takes as long and says the same, whichever was wrong. An app that says another version is answered too, to open a window
  that was locked as the server was updated.
- **`POST /api/v1/accounts/me/sign-out`** ends the session, for an app of any version, as one is closed to be updated.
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
- **`GET /api/v1/production/stock?inDateOn=&besides=`**: each item in use linked to TinapayanRMS, with its stock on hand
  (`inDateOn` and `besides` are still sent, and change nothing: with no expiry every day has it all) and Promised 0, as
  nothing is promised before it's transferred (ADR 0050).
- **Its requisition and return calls are retired** (ADR 0050): `PUT` and `GET /api/v1/production/requisitions/{id}`,
  `POST …/requisitions/{id}/cancel` and `PUT /api/v1/production/returns/{id}` answer 404. The warehouse types the
  department's slip in as a material transfer.

## The price list

TinapayanRMS's, with a key made for it in `X-Api-Key` (ADR 0039; `PriceListEndpoints`, `IPriceList`). It's read only, and the key opens
nothing else, as production's doesn't open this.

- **`GET /api/v1/prices/status`**: the server's name and version.
- **`GET /api/v1/prices/items`**: each item in use with its standard unit, what one weighs and how long it is (ADR 0040), and each supplier's last price before discount, the unit it's of (the item's purchasing unit, ADR 0052),
  any VAT in it (its `VatRate` is always 0, ADR 0053), and the day the price was set.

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
- **An app's connection that's lost is tried again until it's back** (`ChangeFeedClient`): at once, after two seconds, then
  every 10 seconds while someone is signed in, and the screens load again once it is (ADR 0005).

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
- Stopped as it starts (by Windows, as setup puts a failed install back, or while it waits for PostgreSQL), the server
  ends as if stopped a moment later (`ServerHost.RunAsync`), telling Windows so. Windows takes a service that ends without
  a word for a crash, whose report keeps its files held a while longer, and starts it again.
- `TinapayanMMS.Server.exe --reset-password <user>` gives the user the password on its standard input's first line, makes
  them active again and ends their sign-ins (`Reset-Password.ps1`).

## Setting it up

`Setup-Server.ps1` (in `scripts`), run once as an administrator on the PC that holds PostgreSQL 19, sets MMS Server up
by hand: the `tinapayanmms` role and MMS's section of the database the business's apps share, `tinapayan`, the service's `pgpass.conf` and its settings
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
  `%ProgramData%\Tinapayan\Postgres\pgpass.conf`, the business's apps' one place for it, for Administrators and SYSTEM alone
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
