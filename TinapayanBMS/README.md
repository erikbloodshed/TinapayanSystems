# TinapayanBMS

Preweighing for Tinapayan Festival Bakeshoppe. Staff weigh a mix's ingredients out ahead of mixing, split into component groups such as Main, Dry and Wet, one pack per group per batch. The app keeps track of the packs on the shelf: when they were weighed, when they should be used by, and whether they were used or thrown away.

It also runs Production's side of the order procedure, SOP-PRD-001 (*Consolidated Order to Batching*): the Order Register of the customer Sales Orders and store replenishment orders the Main Store forwards, each checked against the products' notice, capacity and QA's High-Risk Product List and then accepted or declined; standing orders; the Production Schedule made from the accepted orders and approved by the Production Supervisor; the numbered Batch Sheets weighed into their kits, check-weighed by QA, released and received on the line; the Daily Check Log; and the pre-weigh department's stock: stock cards per lot, the Material Requirement with pre-weigh counted against it and the warehouse's stock read from TinapayanMMS, Stock Adjustment Requests, the Material Requisition & Transfer, approved and released in TinapayanMMS and counted in here, and what the kits used. This took over from TinapayanSOC (Sales Order Consolidation), which is retired.

The recipes come from TinapayanRMS, the business's recipe and costing app. TinapayanBMS reads them through RMS's Recipe API, on the same PC or across the business's network.

## Using the app

Read the **[User Manual](docs/user-manual.md)**.

## Developing

TinapayanBMS is a desktop app on .NET 11 over PostgreSQL through EF Core. It was ported from WPF to a .NET MAUI Blazor Hybrid window with Syncfusion Blazor, built and behaving as TinapayanRMS's is ([PLAN.md](PLAN.md), "The port to .NET MAUI Blazor Hybrid", 2026-11-28 and 29); the WPF app is at the tag `wpf-final`. It installs with the setup the business's apps share (`scripts/Build-Installer.ps1`). It follows TinapayanRMS's conventions, and parts of its plumbing were copied from it.

Read the **[Developer Manual](docs/developer-manual.md)**, and [PLAN.md](PLAN.md) for the design decisions.

```sh
powershell -ExecutionPolicy Bypass -File scripts/Setup-Database.ps1   # once: the role and its password file (the app makes and updates its database)
dotnet build TinapayanBMS.slnx
dotnet test --solution TinapayanBMS.slnx
```
