# TinapayanPreweigh

Preweighing for Tinapayan Festival Bakeshoppe. Staff weigh a mix's ingredients out ahead of mixing, split into component groups such as Main, Dry and Wet, one pack per group per batch. The app keeps track of the packs on the shelf: when they were weighed, when they should be used by, and whether they were used or thrown away.

The recipes come from TinapayanRMS, the shop's recipe and costing app. Preweigh reads them through RMS's Recipe API, on the same PC or across the shop's network.

## Using the app

Read the **[User Manual](docs/user-manual.md)**.

## Developing

TinapayanPreweigh is a WPF desktop app on .NET 11, with Syncfusion controls and ReactiveUI ViewModels, over PostgreSQL through EF Core. It follows TinapayanRMS's conventions, and parts of its plumbing were copied from it.

Read the **[Developer Manual](docs/developer-manual.md)**, and [PLAN.md](PLAN.md) for the design decisions.

```sh
powershell -ExecutionPolicy Bypass -File scripts/Setup-Database.ps1   # once: the role, the database and its migrations
dotnet build TinapayanPreweigh.slnx
dotnet test --solution TinapayanPreweigh.slnx
dotnet run --project src/TinapayanPreweigh.UI                          # needs SYNCFUSION_LICENSE_KEY
```
