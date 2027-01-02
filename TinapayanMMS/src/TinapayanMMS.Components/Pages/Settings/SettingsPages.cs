using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Settings;

namespace TinapayanMMS.Components.Pages.Settings;

/// <summary>
/// Settings' pages, by entry (the repository's docs/adr/0024-settings-entries-with-tabs.md). The server's
/// own are an administrator's alone.
/// </summary>
public static class SettingsPages
{
    private static readonly SettingsGroup StockGroup = new("Stock and Purchasing", AppIcon.Items);

    private static readonly SettingsGroup UsersGroup = new("Users", AppIcon.Users);

    private static readonly Func<IServiceProvider, bool> Administrators = services => services.GetRequiredService<CurrentUserState>().IsAdministrator;

    public static SettingsPage Company { get; } = new(
        "Company", SettingsGroup.Company, typeof(CompanyPage<CompanyState>),
        "The company's name, address and logo, in the window's title and on each printout.", SettingsReach.Everyone)
    {
        TabName = "Details",
        Holds = ["Company Name", "Business Name", "Address", "Logo"],
    };

    public static SettingsPage StockAndPurchasing { get; } = new(
        "Stock and Purchasing", StockGroup, typeof(Stores),
        "What receiving asks for, and whether stock may go below 0.",
        SettingsReach.Everyone)
    {
        Holds = ["Receiving", "Sublocation", "Negative Stock", "Below Zero"],
    };

    public static SettingsPage Printing { get; } = new(
        "Printing", SettingsGroup.Company, typeof(Printing), "The paper, and what is on each printout.", SettingsReach.Everyone)
    {
        Holds = ["Paper", "Orientation", "Margins", "Footer Note", "Type Size"],
    };

    public static SettingsPage Categories { get; } = new(
        "Categories", SettingsGroup.Lists, typeof(Categories), "What items are filed under.", SettingsReach.Everyone);

    public static SettingsPage Departments { get; } = new(
        "Departments", SettingsGroup.Lists, typeof(Departments), "The departments that request stock from the warehouse.", SettingsReach.Everyone);

    public static SettingsPage Locations { get; } = new(
        "Locations", SettingsGroup.Lists, typeof(Locations), "The places stock is kept, with the shelves and bins in each.", SettingsReach.Everyone)
    {
        Holds = ["Sublocations", "Default location"],
    };

    public static SettingsPage TaxingSchemes { get; } = new(
        "Taxing Schemes", SettingsGroup.Lists, typeof(TaxingSchemes), "What a purchase order is taxed at.", SettingsReach.Everyone)
    {
        Holds = ["VAT", "Tax Name", "Rate"],
    };

    public static SettingsPage UnitsOfMeasure { get; } = new(
        "Units of Measure", SettingsGroup.Lists, typeof(UnitsOfMeasure), "The units stock is counted, purchased and issued in.", SettingsReach.Everyone);

    public static SettingsPage MyAccount { get; } = new(
        "My Account", SettingsGroup.Personal, typeof(MyAccount), "Your own password, and where your new forms start.", SettingsReach.You)
    {
        Holds = ["Default Location", "Change My Password"],
    };

    public static SettingsPage Keyboard { get; } = new(
        "Keyboard", SettingsGroup.Personal, typeof(Keyboard), "Work the application from the keyboard, as the Vim editor is.", SettingsReach.YouOnThisPc)
    {
        Holds = ["Vim keys"],
    };

    public static SettingsPage ConnectedApps { get; } = new(
        "Connected Applications", SettingsGroup.Connections, typeof(ConnectedApps), "The keys the business's other applications use to request data from MMS.", SettingsReach.Everyone)
    {
        Holds = ["Make a Key", "TinapayanRMS", "TinapayanBMS"],
        IsListed = Administrators,
    };

    public static SettingsPage ServerCertificate { get; } = new(
        "Server Certificate", SettingsGroup.Connections, typeof(ServerCertificate), "How a computer knows it has reached this MMS Server.", SettingsReach.ThisPc)
    {
        Holds = ["Fingerprint"],
        IsListed = Administrators,
    };

    public static SettingsPage Users { get; } = new(
        "Users", UsersGroup, typeof(Users), "Who can sign in, and what each may see and change.", SettingsReach.Everyone)
    {
        Holds = ["New User", "Password", "Administrator", "Rights"],
        IsListed = Administrators,
    };

    public static SettingsPage SignIns { get; } = new(
        "Sign-Ins", UsersGroup, typeof(SignIns), "Who is signed in now, how long a sign-in lasts, and when an idle window locks.",
        SettingsReach.Everyone)
    {
        Holds = ["Signed In", "Sign-In Hours", "Lock After", "Auto-Lock"],
        IsListed = Administrators,
    };

    public static SettingsPage ImportAndExport { get; } = new(
        "Import and Export", SettingsGroup.Data, typeof(Data), "Items, suppliers and stock, to and from files Excel opens.", SettingsReach.Everyone)
    {
        Holds = ["CSV files", "Excel", "Opening stock", "Supplier Catalogs"],
        IsListed = Administrators,
    };

    public static SettingsPage Backups { get; } = new(
        "Backups", SettingsGroup.Data, typeof(ServerBackups), "Copies of all of MMS's data, taken by the server and kept on its computer.", SettingsReach.Everyone)
    {
        Holds = ["Back Up Now", "Also Copy To"],
        IsListed = Administrators,
    };

    public static SettingsPage MasterReset { get; } = new(
        "Master Reset", SettingsGroup.Data, typeof(MasterReset), "Restores MMS to its state when it was installed.", SettingsReach.Everyone)
    {
        Holds = ["Delete everything", "Start over"],
        IsListed = Administrators,
        ClearsData = true,
    };

    public static SettingsPage About { get; } = new(
        "About", SettingsGroup.About, typeof(AboutApp), "The application's version, and the server and database it uses.", SettingsReach.ThisPc)
    {
        Holds = ["Version", "PostgreSQL", "Server address"],
    };

    /// <summary>Every page, in the order they're listed: an entry is where the first of its pages is.</summary>
    public static IReadOnlyList<SettingsPage> All { get; } =
    [
        Company, Printing,
        StockAndPurchasing,
        Categories, Departments, Locations, TaxingSchemes, UnitsOfMeasure,
        MyAccount, Keyboard,
        ConnectedApps, ServerCertificate,
        Users, SignIns,
        Backups, ImportAndExport, MasterReset,
        About,
    ];
}
