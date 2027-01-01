# 0002. Client and server: the app reaches its use cases through MMS Server

**Status:** Accepted, 2026-12-08, the owner: "Implement client/server where one version of this app is the client, the
other is the server and can communicate over LAN both of which has a sign in password", then, asked how the server
runs, "Windows service + app". The service's install follows TinapayanRMS's Recipe API (its ADR 0021).

## Context

TinapayanRMS, TinapayanBMS and TinapayanSMS each open their own database from every PC: TinapayanBMS and TinapayanSMS
open PostgreSQL's port to the business's network (`Setup-Network.ps1`) and put the app's role password in every Windows
user's `pgpass.conf`. That suits one person at one PC. MMS is used by several people at once, in separate roles: the
warehouse receives and releases, production files requisitions, supervisors approve, a manager approves adjustments.

- **Rights need a place to be enforced.** A rule checked only in each PC's app can be skipped by anyone with the
  database's password, which every PC would hold.
- **Stock is shared and contended.** Two releases of the last of a lot, from two PCs, must not both succeed. Locks and
  transactions are one server's to hold, not many PCs'.
- **The workflow crosses PCs.** A supervisor should see a requisition the moment it's filed (ADR 0005); that needs one
  place every PC is connected to.
- **The use cases are already a seam.** TinapayanRMS's screens reach the data only through `UseCases` interfaces
  (`I*Queries`, `I*Editor`) whose calls take and give records (its ADR 0002). Each call is one transaction.

## Decision

```
MMS app (every PC)                                    MMS Server (Windows service, on the database's PC)
  Components ─► Presentation ─► UseCases interfaces     Endpoints ─► UseCases implementations
       └──────► Client (HTTPS, SignalR) ═══LAN════════►  sessions · rights · ChangesHub
                                                          └─► Infrastructure ─► PostgreSQL (localhost only)
```

- **MMS Server** (`TinapayanMMS.Server`) is an ASP.NET Core app run as a Windows service (`TinapayanMMSServer`,
  `Microsoft.Extensions.Hosting.WindowsServices`) on the PC that holds PostgreSQL. It's the only thing that connects to
  the database. In development it runs as a console app (`dotnet run`).
- **The MMS app runs on every PC, the server's PC included**, and reaches the server at `https://<server>:5292`
  (ADR 0003). The app holds no connection string and no database password.
- **The use cases are the contract** (ADR 0010). Each `I*Queries` and `I*Editor` is implemented twice: on the server
  by its real class, `internal` to `UseCases` and registered by `AddTinapayanMMSUseCases()`; in `TinapayanMMS.Client`
  by an HTTP class (`RequisitionEditorClient : IRequisitionEditor`). The screens hold the interface and can't tell
  which.
- **The wire is JSON over HTTPS**: minimal-API endpoints under `/api/v1/<area>/...`, one per use-case method, taking and
  giving `UseCases`' records, serialised with source-generated `System.Text.Json`. Within `/api/v1` a record gains
  members and never loses or renames one.
- **Failures cross as status codes and come back as the same exceptions**: a `BusinessRuleException` is 422 with its
  text, a stale save 409, an ended session 401, a missing right 403. `Client` throws them again on the app's side, so
  `Failure.Of` and the screens are as TinapayanRMS's. An unreachable server is a failure of its own: "Can't reach MMS
  Server at office-pc. Check it's on, then try again."
- **`/status` names the app and its version**, for setup to read. **An app of another version than the server's is
  refused**, with a message saying which PC to update (amended 2026-12-23, below).
- **The server updates the database**: it applies pending migrations as it starts, after a Before-update backup, as
  TinapayanRMS's app does as it opens.

## Consequences

- PostgreSQL never opens to the network: no `Setup-Network.ps1`, and no database password on any PC but the server's.
- Rights, rules and stock locks live in one process (ADR 0004, ADR 0022).
- Two implementations of every use case to keep in step. `Server.Tests` runs every client method against the real
  server in memory (`Microsoft.AspNetCore.TestHost`) on a real database, and an architecture test fails when an
  interface method has no endpoint or no client.
- The server's PC has to be on for anyone to work. The MSI installs the service to start with Windows, so it runs
  whether or not anyone is signed in.
- A screen's call is a network round trip. The use cases are already coarse (one save, one load), and the business's LAN is
  short.

## Rejected

- **Every PC opens the database**, as the siblings do. Rights couldn't be enforced, and every PC would hold the role's
  password.
- **The app in server mode** (the server's PC hosting the API in its window). Closing that window, or signing out of
  Windows, would stop every other PC.
- **gRPC with the interfaces as service contracts** (protobuf-net.Grpc). Less code per method, but a library the wire is
  built around, attributes on every record, and HTTP/2 without TLS on the LAN; JSON endpoints are the family's pattern
  (TinapayanRMS's Recipe API, TinapayanSMS's Sales Order API) and read in any tool.
- **A generic RPC through `DispatchProxy`.** No endpoints to write, but nothing a reader or a test can see, and every
  change to a signature silently a change to the wire.

## Amended 2026-12-23: the server refuses an app of another version

This record decided it, and ADRs 0027, 0042, 0046 to 0048 and 0051 to 0053 rely on it, but nothing did it: only setup
read `/status`. What that costs showed once Reorder Stock's prices came to have their VAT in them (ADR 0053). An app from
before that sends them without it, the server takes them as having it, and orders are made at prices too low, with nothing
to say so. The owner: "yes, make MMS Server refuse a different app version".

- **The app says its version with each request** (`X-App-Version`, `ServerOptions.AppVersion`): its program's, as
  Settings' About shows it. Its libraries say another, as a setup's build gives the version to the program alone.
- **The server answers only its own** (`AppVersionCheck`, `AppVersionRules`). Any other is refused before its request is
  read, a session looked up or anything saved, as a rule's refusal (422), which names both versions, the PC that's behind
  and the setup to run there. The two have to be equal, not near: `CurrentApiVersion` was to be raised with the wire, and
  stayed 1 through all those records, where a setup's version can't be forgotten.
- **A window locked over someone's work still opens to their password**, for what they typed to be read, though it can't be
  saved any more: the sign-in is answered to an app that says another version (`ForTheApp.AlsoAnother`). Anyone else's is
  refused before it, as the panel asks where the sign-in stands first, when it opens and again before a sign-in: the server
  may have been updated since it opened.
- **Signing out is answered to any app**: one is closed to be updated, and its session ends with it.
- **An app from before this says no version**, and is refused the same way. Its sign-in panel shows no refusal until
  someone signs in, so it's still let ask where the sign-in stands (`ForTheApp.AlsoUntold`).
- **Whoever else asks isn't checked**: setup (`/status`), the business's other apps, which their keys let in to endpoints of
  their own (ADRs 0038 and 0039), and the line for changes, which says only that something changed. By it, an app left open
  as the server is updated loads its screens again, and so learns at once that it's refused. `EndpointMap` has the app's
  own endpoints as one group, and a test lists what answers any version (`ContractTests`).
- **In development** the app says 1.0 and the server is 1.0.0, which count as the same: a Debug app works with a Debug
  server, and an installed server refuses it.
- **A server from before this refuses nobody**, so the server's PC is updated first, as the manual says. Setup warns of two
  versions as it installs a workstation, not as it updates one.
- **Going back from an update** leaves the workstations newer than the server, which refuses them: `Undo-Update.ps1` and the
  manual say to put each back too, as the app's own words there would have the update made again.

**Rejected**: the app comparing `/status` with its own version as it opens. One left open while the server is updated
wouldn't ask again, and those installed already never would.
