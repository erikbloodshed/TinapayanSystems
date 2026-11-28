# TinapayanBMS

Preweighing for Tinapayan Festival Bakeshoppe. Staff weigh a mix's ingredients out ahead of mixing, split into component groups such as Main, Dry and Wet, one pack per group per batch. The app keeps track of the packs on the shelf: when they were weighed, when they should be used by, and whether they were used or thrown away.

The recipes come from TinapayanRMS, the shop's recipe and costing app. TinapayanBMS reads them through RMS's Recipe API, on the same PC or across the shop's network.

## Using the app

Read the **[User Manual](docs/user-manual.md)**.

## Developing

TinapayanBMS is a desktop app on .NET 11 over PostgreSQL through EF Core. It's being ported from WPF to a .NET MAUI Blazor Hybrid window with Syncfusion Blazor, built and behaving as TinapayanRMS's is ([PLAN.md](PLAN.md), "The port to .NET MAUI Blazor Hybrid"). The new window is on branch `maui-port`, its screens coming into it one at a time; until it's done, the WPF app is on `main` and at the tag `wpf-final`. It follows TinapayanRMS's conventions, and parts of its plumbing were copied from it.

Read the **[Developer Manual](docs/developer-manual.md)**, and [PLAN.md](PLAN.md) for the design decisions.

```sh
powershell -ExecutionPolicy Bypass -File scripts/Setup-Database.ps1   # once: the role and its password file (the app makes and updates its database)
dotnet build TinapayanBMS.slnx
dotnet test --solution TinapayanBMS.slnx
```
