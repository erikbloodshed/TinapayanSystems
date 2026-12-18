using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Settings;
using TinapayanMMS.Presentation.App;

namespace TinapayanMMS.Components.Pages.Settings;

/// <summary>
/// Settings' pages, in the groups every app's Settings has (the repository's docs/adr/0013-settings-in-groups.md). The server's
/// own are an administrator's alone.
/// </summary>
public static class SettingsPages
{
    private static readonly Func<IServiceProvider, bool> Administrators = services => services.GetRequiredService<CurrentUserState>().IsAdministrator;

    public static SettingsPage StockAndPurchasing { get; } = new(
        "Stock and Purchasing", SettingsGroup.Shop, typeof(Stores), "When stock counts as near its expiry, and what receiving asks for.",
        SettingsReach.Everyone)
    {
        Holds = ["Near Expiry", "Receiving", "Lot", "Expiry", "Sublocation", "Temperature"],
    };

    public static SettingsPage Printing { get; } = new(
        "Printing", SettingsGroup.Shop, typeof(Printing), "The paper, the shop's heading, and what's on each printout.", SettingsReach.Everyone)
    {
        Holds = ["Paper", "Orientation", "Margins", "Shop Name", "Address Line", "Logo", "Note at the Foot", "Type Size"],
    };

    public static SettingsPage Categories { get; } = new(
        "Categories", SettingsGroup.Lists, typeof(Categories), "What items are filed under, and the codes new ones get.", SettingsReach.Everyone)
    {
        Holds = ["Code Format"],
    };

    public static SettingsPage Departments { get; } = new(
        "Departments", SettingsGroup.Lists, typeof(Departments), "Who asks the warehouse for stock.", SettingsReach.Everyone);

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
        "Units of Measure", SettingsGroup.Lists, typeof(UnitsOfMeasure), "The units stock is counted, bought and issued in.", SettingsReach.Everyone);

    public static SettingsPage MyAccount { get; } = new(
        "My Account", SettingsGroup.Personal, typeof(MyAccount), "Your own password, and where your new forms start.", SettingsReach.You)
    {
        Holds = ["Default Location", "Change My Password"],
    };

    public static SettingsPage Keyboard { get; } = new(
        "Keyboard", SettingsGroup.Personal, typeof(Keyboard), "Work the app from the keyboard, as the Vim editor is.", SettingsReach.YouOnThisPc)
    {
        Holds = ["Vim keys"],
    };

    public static SettingsPage ConnectedApps { get; } = new(
        "Connected Apps", SettingsGroup.Connections, typeof(ConnectedApps), "The keys the shop's other apps ask MMS for things with.", SettingsReach.Everyone)
    {
        Holds = ["Make a Key", "TinapayanRMS", "TinapayanBMS"],
        IsListed = Administrators,
    };

    public static SettingsPage ServerCertificate { get; } = new(
        "Server Certificate", SettingsGroup.Connections, typeof(ServerCertificate), "How a PC knows it has reached this MMS Server.", SettingsReach.ThisPc)
    {
        Holds = ["Fingerprint"],
        IsListed = Administrators,
    };

    public static SettingsPage Users { get; } = new(
        "Users", SettingsGroup.System, typeof(Users), "Who can sign in, and what each may see and change.", SettingsReach.Everyone)
    {
        Holds = ["New User", "Password", "Administrator", "Rights"],
        IsListed = Administrators,
    };

    public static SettingsPage SignIns { get; } = new(
        "Sign-Ins", SettingsGroup.System, typeof(SignIns), "Who is signed in now, how long a sign-in lasts, and when an idle window locks.",
        SettingsReach.Everyone)
    {
        Holds = ["Signed In", "Sign-In Hours", "Lock After", "Auto-Lock"],
        IsListed = Administrators,
    };

    public static SettingsPage ImportAndExport { get; } = new(
        "Import and Export", SettingsGroup.System, typeof(Data), "Items, suppliers and stock, to and from files Excel opens.", SettingsReach.Everyone)
    {
        Holds = ["CSV files", "Excel", "Opening stock", "Supplier Catalogs"],
        IsListed = Administrators,
    };

    public static SettingsPage Backups { get; } = new(
        "Backups", SettingsGroup.System, typeof(ServerBackups), "Copies of all of MMS's data, taken by the server and kept on its PC.", SettingsReach.Everyone)
    {
        Holds = ["Back Up Now", "Also Copy To"],
        IsListed = Administrators,
    };

    public static SettingsPage MasterReset { get; } = new(
        "Master Reset", SettingsGroup.System, typeof(MasterReset), "Puts MMS back as it was the day it was installed.", SettingsReach.Everyone)
    {
        Holds = ["Delete everything", "Start over"],
        IsListed = Administrators,
        ClearsData = true,
    };

    public static SettingsPage About { get; } = new(
        "About", SettingsGroup.System, typeof(AboutApp), "The app's version, and the server and database it uses.", SettingsReach.ThisPc)
    {
        Holds = ["Version", "PostgreSQL", "Server address"],
    };

    /// <summary>Every page, in the order its group lists it.</summary>
    public static IReadOnlyList<SettingsPage> All { get; } =
    [
        StockAndPurchasing, Printing,
        Categories, Departments, Locations, TaxingSchemes, UnitsOfMeasure,
        MyAccount, Keyboard,
        ConnectedApps, ServerCertificate,
        Users, SignIns, ImportAndExport, Backups, MasterReset, About,
    ];
}
