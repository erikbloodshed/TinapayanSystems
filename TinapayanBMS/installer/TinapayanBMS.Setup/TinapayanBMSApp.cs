using Tinapayan.Shared.Setup;

namespace TinapayanBMS.Setup;

/// <summary>
/// TinapayanBMS as its setup installs it (the repository's docs/adr/0003): everything TinapayanBMS-Setup.exe knows of its app.
/// The names are the business's installs' for good: a new one would leave the old behind on its PCs.
/// </summary>
public static class TinapayanBMSApp
{
    public static AppDescription Description { get; } = new()
    {
        Name = "TinapayanBMS",
        Accent = (30, 102, 245),
        About = "Production planning and preweighing for Tinapayan Festival Bakeshoppe.",
        Exe = "TinapayanBMS.Maui.exe",
        Role = "tinapayanbms",
        Database = "tinapayan",
        Section = "bms",
        EarlierDatabase = "tinapayanbms",
        Keeps = "batches, orders and stock",
        MsiUpgradeCode = "{A1615E5E-2ADC-4177-9D93-53DB5DD4D464}",
        EarlierPasswordPlaces = ["TinapayanRMS", "TinapayanMMS"],
    };
}
