# TinapayanSystems

The systems of Tinapayan Festival Bakeshoppe, one folder each:

| Folder | System |
|---|---|
| [TinapayanRMS](TinapayanRMS/README.md) | Recipe management and costing, with the Recipe API |
| [TinapayanBMS](TinapayanBMS/README.md) | Preweighing and Production's side of the order procedure |
| [TinapayanSMS](TinapayanSMS/README.md) | Sales orders, with the Sales Order API |
| [TinapayanMMS](TinapayanMMS/README.md) | Raw-materials stores |

Each folder was its own repository until they were brought together here, history included. Each still builds, tests and installs on its own: work inside the folder, as its README and CLAUDE.md describe. The app's tags carry its folder's name, such as `TinapayanRMS/wpf-final`.

There's no CI (2026-12-11): each app's checks, the build with warnings as errors, the missing-migration check and the whole suite, run on the developer's PC before a push, as its CLAUDE.md says.
