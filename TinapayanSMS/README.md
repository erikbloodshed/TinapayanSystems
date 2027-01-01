# TinapayanSMS

The Sales Order Management System of Tinapayan Festival Bakeshoppe. It keeps the business's customers, with the prices each one pays, its products, and the sales orders taken for them, with VAT, discounts, the Senior Citizen and PWD discount and expanded withholding tax worked out as Philippine rules have them, and reports the sales by day, customer and product.

A confirmed order goes on to Production in **TinapayanBMS**, which takes it into its Order Register over the business's network through TinapayanSMS's read-only **Sales Order API**.

## Using the app

Read the **[User Manual](docs/user-manual.md)**.

## Developing

TinapayanSMS is a desktop app on .NET 11 over PostgreSQL through EF Core, in a .NET MAUI Blazor Hybrid window with Syncfusion Blazor, built and behaving as [TinapayanRMS](../TinapayanRMS) and [TinapayanBMS](../TinapayanBMS) are.

Read the **[Developer Manual](docs/developer-manual.md)**, and [PLAN.md](PLAN.md) for the design decisions.

```sh
powershell -ExecutionPolicy Bypass -File scripts/Setup-Database.ps1   # once: the role and its password file (the app makes and updates its database)
dotnet build TinapayanSMS.slnx
dotnet test --solution TinapayanSMS.slnx
dotnet run --project src/TinapayanSMS.Maui              # the app
dotnet run --project src/TinapayanSMS.SalesOrderApi     # the Sales Order API, on http://localhost:5291
```
