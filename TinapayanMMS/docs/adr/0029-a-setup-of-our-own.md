# 0029. A setup of our own: one TinapayanMMS-Setup.exe that installs what a PC lacks

**Status:** Superseded on 2026-12-10 by ADR 0031 (a terminal setup with its own rollback, no WiX), but for its rules on
the postgres password, which stand. Accepted, 2026-12-10, the owner: "please improve the installation process of this
app … similar to those professional apps. One thing I like is the script downloading and installing .net runtime and
postgresql if another pc doesn't have it. additionally, if the app exist on the pc, the password for postgres will never
be ask again." Offered three ways, they chose a setup window of our own; asked how PostgreSQL's password is set when
setup installs it, they chose one setup makes and keeps; and they took every extra offered: finding the server on the
network (ADR 0030), an offline setup too, and pgAdmin with PostgreSQL.

## Context

The MSI (`installer/Package.wxs`, Phase 12) can't install anything it needs. A PC without the .NET 11 Runtime stops it
with a link to Microsoft's download page; the server's PC must have the ASP.NET Core Runtime 11 and PostgreSQL 19,
installed by hand with EDB's installer, before MMS Server can be. Its pages are WiX's feature tree and two of our own; the
PostgreSQL page asked for the `postgres` password and, "only if it's there already", the `tinapayanmms` one, which nobody
outside development can answer. Until 2026-12-10 every update asked for the postgres password again.

An MSI can't download or run another installer: that takes a bootstrapper. WiX 5's is Burn, a `setup.exe` that carries a
chain of packages, detects which are there, downloads the rest (each checked against its hash) and installs them in
order, with one elevation and one entry in Apps & features. Its user interface is a bootstrapper application (BA), its
own process since WiX 5. WiX's standard one (WixStdBA) is a fixed set of Win32 pages that can't check what's typed;
our own can be anything.

## Decision

- **`TinapayanMMS-Setup-<version>.exe` is how TinapayanMMS is installed**, a WiX 5.0.2 Burn bundle (`installer/Bundle/`),
  built by `scripts/Build-Installer.ps1` beside the MSI. It chains, each detected first and installed only where missing:
  the WebView2 Runtime; the .NET Runtime 11; on the server's PC the ASP.NET Core Runtime 11 and PostgreSQL 19 with pgAdmin
  (EDB's installer, unattended, Stack Builder left out); then the MSI, with its Server feature by the PC's role. The
  prerequisites are permanent: an uninstall leaves them, and PostgreSQL's data with them. Their versions, addresses and
  hashes are in `installer/Bundle/prerequisites.json`, which `Build-Installer.ps1 -UpdatePrerequisites` rewrites.
- **Two setups from one source**: the usual one (the MSI inside, the prerequisites downloaded when missing), and
  `-Offline.exe` (`Build-Installer.ps1 -Offline`, a build of its own) with every prerequisite inside, the WebView2
  Runtime's full installer among them, for a PC without internet. `setup.exe /layout <folder>` also makes an offline
  copy.
- **Its window is ours**: a WPF bootstrapper application on .NET Framework 4.7.2, which every Windows the app supports
  has (Windows 10 1809 ships it), so it runs before anything is installed. It has the app's look (ADR 0007's Catppuccin
  Latte with its Mauve accent, its icon and title bar), asks whether the PC is a workstation or the server's PC, finds
  and checks the server (ADR 0030), checks a typed postgres password at once, shows what it will download and each step
  as it goes, and ends with Open TinapayanMMS. Run again, or from Apps & features' Change, it adds or removes MMS Server,
  changes the server's address, repairs or uninstalls; a newer one updates in one click, asking nothing.
- **Two projects hold it, placed in the layers (ADR 0010)**: `installer/TinapayanMMS.Setup.Core` (.NET Standard 2.0, no
  UI framework) has the setup's state and rules, as Presentation has the screens'; `installer/TinapayanMMS.Setup` (WPF)
  is the window and Burn's events, on `WixToolset.BootstrapperApplicationApi` 5.0.2. `tests/TinapayanMMS.Setup.Tests`
  tests the rules and the state's flows; Server.Tests tests the finding and checking against MMS Server itself.
- **The postgres password is asked once at most, ever.** Not on a workstation; not where MMS Server is set up already
  (`ServerConfigured`); not where setup installs PostgreSQL itself: it makes the password (32 letters and digits), keeps
  it in `%ProgramData%\TinapayanMMS\Postgres\pgpass.conf`, readable by Administrators and SYSTEM alone, before PostgreSQL
  is installed with it (so a cancelled or failed install never leaves a password nobody knows), and shows it once at the
  end for pgAdmin. Where someone else installed PostgreSQL, it's asked once, checked as it's typed, and kept the same
  way by `Setup-Server.ps1`. `PostgresPasswordKept` in `HKLM\Software\TinapayanMMS` tells later setups it's there.
- **The `tinapayanmms` account's password is never asked of the installer**: setup takes it from the installing user's
  own `pgpass.conf` (a developer's PC), and otherwise `Setup-Database.ps1` gives the role a new password as postgres.
- **The MSI stays**, usable on its own (`msiexec`, for IT), with its PostgreSQL page down to the postgres box.

## Consequences

- A PC needs only the setup file, and internet when something is missing; the server's PC is ready with nothing
  installed by hand.
- The setup is code of ours: a WPF project on .NET Framework, outside .NET 11, with its own tests. WiX 5.0.2's BA API is
  what it's built on, as WiX's SDK already is the MSI's.
- Building the setups downloads the prerequisites once, about 440 MB (the WebView2 Runtime's full installer, for the
  offline setup, is 280 MB of it). The usual setup is about 85 MB, the offline one about 510 MB.
- The setup isn't signed: Windows SmartScreen may warn about one downloaded from the internet. Copied from a USB stick
  or a shared folder, it doesn't.
- The postgres password is kept on the server's PC, readable by its administrators, as `pgpass.conf` keeps the
  `tinapayanmms` one.

## Rejected

- **WiX's standard window (WixStdBA), with the app's logo**: less code, but its pages can't check an address or a
  password, a mistake shows only as a failed install, and changing the PC's role means uninstalling it.
- **A setup script beside the MSI**: a console window, not an app's installer.
- **Inno Setup**: a second installer toolkit, and the MSI's upgrades, repairs and rollback would be lost or rebuilt.
- **A BA on .NET 11**: it would need .NET installed before it runs (WiX's prerequisite BA, a second window first), or
  carry the runtime, some 60 MB.
- **WiX 6 or later**: their licence asks for the Open Source Maintenance Fee; 5.0.2 is the last under the plain MS-RL.
- **Publishing the app and the server self-contained**, needing no .NET at all: the owner wanted .NET installed, which
  Windows Update then keeps patched, rather than a runtime that changes only with our updates.
- **A postgres password typed by the owner when setup installs PostgreSQL**: one more thing to remember; the generated
  one is shown at the end and kept for whoever needs it.
