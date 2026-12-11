# TinapayanMMS

The raw-materials stores system of Tinapayan Festival Bakeshoppe. Stock comes in from suppliers and goes out to the
departments: the warehouse receives deliveries, production, the store, the kitchen and the rest file requisitions, a
supervisor approves them, the warehouse releases the materials earliest expiry first, and what isn't used comes back.
Purchase orders, Reorder Stock, wastage, adjustments, count sheets and transfers keep the stock right, by lot and
expiry, at every location.

## Using the app

Read the **[User Manual](docs/user-manual.md)**.

## Developing

TinapayanMMS is client and server on .NET 11. **MMS Server**, an ASP.NET Core Windows service, holds the PostgreSQL 19
database; **the MMS app**, a .NET MAUI Blazor Hybrid window with Syncfusion Blazor screens, runs on every PC and reaches
the server over HTTPS. Building the app needs the `maui-windows` workload.

Read the **[Developer Manual](docs/developer-manual.md)**.

- [CLAUDE.md](CLAUDE.md): commands, and what to know before changing code.
- [PLAN.md](PLAN.md): the project guide: tech stack, domain model, architecture and conventions.
- [docs/adr](docs/adr/README.md): why it's built as it is.
- [docs/plan/build-plan.md](docs/plan/build-plan.md): the phases, what's done, and what's left.

```sh
dotnet build TinapayanMMS.slnx
dotnet test --solution TinapayanMMS.slnx
dotnet run --project src/TinapayanMMS.Server
dotnet run --project src/TinapayanMMS.Maui
```

Building the app needs the `SYNCFUSION_LICENSE_KEY` user environment variable set to a Syncfusion licence key. The
build compiles the key in, so the built app runs without the variable.
