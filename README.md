# TinapayanSystems

The systems of Tinapayan Festival Bakeshoppe, one folder each:

| Folder | System |
|---|---|
| [TinapayanRMS](TinapayanRMS/README.md) | Recipe management and costing, with the Recipe API |
| [TinapayanBMS](TinapayanBMS/README.md) | Preweighing and Production's side of the order procedure |
| [TinapayanSMS](TinapayanSMS/README.md) | Sales orders, with the Sales Order API |
| [TinapayanMMS](TinapayanMMS/README.md) | Raw-materials stores |

Each folder was its own repository until they were brought together here, history included. Each still builds, tests and installs on its own: work inside the folder, as its README and CLAUDE.md describe. What they share is at the root: the build settings, the package versions, `scripts/`, the decisions about all four in [docs/adr/](docs/adr/README.md), and the [developer manual](docs/developer-manual.md) of what their screens share. `TinapayanSystems.slnx` opens everything at once. The app's tags carry its folder's name, such as `TinapayanRMS/wpf-final`.

Each app's checks are the build with warnings as errors, the missing-migration check and the whole suite. GitHub runs them after each push and on each pull request, for every app the change reaches, side by side ([ADR 0009](docs/adr/0009-ci-in-parallel.md)). Before a push, `scripts/Check-BeforePush.ps1` runs the tests the commits can affect on the developer's PC ([ADR 0010](docs/adr/0010-a-quick-check-before-a-push.md)).

## Installing them

Each app has a setup of its own, which its `scripts/Build-Installer.ps1` builds. `scripts/Build-AllSetup.ps1` builds all four and one file that carries them, `artifacts/installer/TinapayanSystems-Setup-<version>.exe`: it asks which apps a PC gets and where the business's data is, then runs their setups one after another ([ADR 0012](docs/adr/0012-one-file-for-all-the-apps.md)). Both leave a PC the same.
