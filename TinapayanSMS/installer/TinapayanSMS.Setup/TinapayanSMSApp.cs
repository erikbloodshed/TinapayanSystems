using Tinapayan.Shared.Setup;

namespace TinapayanSMS.Setup;

/// <summary>
/// TinapayanSMS as its setup installs it (the repository's docs/adr/0003): everything TinapayanSMS-Setup.exe knows of its app.
/// The names are the business's installs' for good: a new one would leave the old behind on its PCs.
/// </summary>
public static class TinapayanSMSApp
{
    public static AppDescription Description { get; } = new()
    {
        Name = "TinapayanSMS",
        Accent = (23, 146, 153),
        About = "Sales orders for Tinapayan Festival Bakeshoppe.",
        Exe = "TinapayanSMS.Maui.exe",
        Role = "tinapayansms",
        Database = "tinapayan",
        Section = "sms",
        EarlierDatabase = "tinapayansms",
        Keeps = "customers and sales orders",
        MsiUpgradeCode = "{F00AE85E-8060-4834-A07F-23268D9E17E4}",
        EarlierPasswordPlaces = ["TinapayanRMS", "TinapayanMMS"],
        Service = new ApiDescription
        {
            Title = "Sales Order API",
            Serves = "products and confirmed sales orders",
            ReadBy = "TinapayanBMS",
            ServiceName = "TinapayanSMSSalesOrderApi",
            Port = 5291,
            TestPort = 5298,
            Folder = "SalesOrderApi",
            Exe = "TinapayanSMS.SalesOrderApi.exe",
            SettingsFile = "salesorderapi.json",
            SettingsSection = "SalesOrderApi",
            VersionField = "appVersion",
            ReaderRole = "tinapayansms_reader",
            Switch = "sales-order-api",
        },
    };
}
