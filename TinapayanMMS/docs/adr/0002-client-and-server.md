# 0002. Client and server: the app reaches its use cases through MMS Server

**Status:** Accepted, 2026-12-08, the owner: "Implement client/server where one version of this app is the client, the
other is the server and can communicate over LAN both of which has a sign in password", then, asked how the server
runs, "Windows service + app". The service's install follows TinapayanRMS's Recipe API (its ADR 0021).

## Context

TinapayanRMS, TinapayanBMS and TinapayanSMS each open their own database from every PC: TinapayanBMS and TinapayanSMS
open PostgreSQL's port to the shop's network (`Setup-Network.ps1`) and put the app's role password in every Windows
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
- **`/status` names the app and its version**, and an app of another version is refused with a message to update it.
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
- A screen's call is a network round trip. The use cases are already coarse (one save, one load), and the shop's LAN is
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
