using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Presentation.Settings;

namespace TinapayanRMS.Components.Pages.Settings;

/// <summary>Settings' pages, by entry (the repository's docs/adr/0024-settings-entries-with-tabs.md).</summary>
public static class SettingsPages
{
    private static readonly SettingsGroup CostingGroup = new("Costing", AppIcon.Calculate);

    public static SettingsPage Company { get; } = new(
        "Company", SettingsGroup.Company, typeof(CompanyPage<CompanyState>),
        "The company's name, address and logo, in the window's title and on each printout.", SettingsReach.Everyone)
    {
        TabName = "Details",
        Holds = ["Company Name", "Business Name", "Address", "Logo"],
    };

    public static SettingsPage Costing { get; } = new(
        "Costing", CostingGroup, typeof(CostingDefaults),
        "What a new product's costing starts with, and the rates every product is priced with.", SettingsReach.Everyone)
    {
        TabName = "Rates",
        Holds =
        [
            "New Products In", "Labor %", "Overhead %", "Administrative %", "Markup %", "Cost Buffer %", "VAT %", "Wastage %", "Price Rounding",
            "Warn Below %", "Recalculate Costs",
        ],
    };

    public static SettingsPage MonthlyCosts { get; } = new(
        "Monthly Costs", CostingGroup, typeof(MonthlyCosts),
        "What each month cost the business, and the costing percentages it comes to.", SettingsReach.Everyone)
    {
        Holds = ["Month", "Include", "Ingredients", "Labor", "Overhead", "Admin", "Measured Percentages"],
    };

    public static SettingsPage Printing { get; } = new(
        "Printing", SettingsGroup.Company, typeof(Printing),
        "The paper, and what is on each printout.", SettingsReach.Everyone)
    {
        Holds = ["Paper", "Orientation", "Margins", "Footer Note", "Type Size", "Export to PDF"],
    };

    public static SettingsPage MaterialCategories { get; } = new(
        "Material Categories", SettingsGroup.Lists, typeof(RawMaterialCategories), "What raw materials and packaging are filed under.", SettingsReach.Everyone);

    public static SettingsPage ProductCategories { get; } = new(
        "Product Categories", SettingsGroup.Lists, typeof(ProductCategories),
        "What products are filed under, each with costing percentages of its own where it needs them.", SettingsReach.Everyone);

    public static SettingsPage ProductTags { get; } = new(
        "Product Tags", SettingsGroup.Lists, typeof(ProductTags), "Labels to find products by, across their categories.", SettingsReach.Everyone);

    public static SettingsPage RecipeRoles { get; } = new(
        "Recipe Roles", SettingsGroup.Lists, typeof(SubRecipeRoles), "The sections a recipe is made of, in the order it shows them.", SettingsReach.Everyone)
    {
        Holds = ["Sections", "Product-owned", "Into other sections"],
    };

    public static SettingsPage UnitsOfMeasure { get; } = new(
        "Units of Measure", SettingsGroup.Lists, typeof(UnitsOfMeasure), "The units recipes and prices are measured in.", SettingsReach.Everyone);

    public static SettingsPage Keyboard { get; } = new(
        "Keyboard", SettingsGroup.Keyboard, typeof(Keyboard), "Work the application from the keyboard, as the Vim editor is.", SettingsReach.YouOnThisPc)
    {
        Holds = ["Vim keys"],
    };

    public static SettingsPage Mms { get; } = new(
        "TinapayanMMS", SettingsGroup.Connections, typeof(MmsServer), "Where this computer reads the warehouse's prices from.", SettingsReach.YouOnThisPc)
    {
        Holds = ["MMS Server", "Address", "Key", "Fingerprint"],
    };

    public static SettingsPage PasswordAndLock { get; } = new(
        "Password and Lock", SettingsGroup.PasswordAndLock, typeof(Security), "The application's password, and when the window locks itself.", SettingsReach.Everyone)
    {
        Holds = ["Security", "Change Password", "Auto-Lock", "Lock After (Minutes)"],
    };

    public static SettingsPage Backups { get; } = new(
        "Backups", SettingsGroup.Data, typeof(DatabaseBackups), "Copies of all of the application's data, taken each day and when you ask.", SettingsReach.ThisPc)
    {
        Holds = ["Back Up Now", "Also Copy To", "Restore", "Restore from File", "Restore as New Database"],
    };

    public static SettingsPage Databases { get; } = new(
        "Databases", SettingsGroup.Data, typeof(Databases), "Which set of data the application works in: the business's own, a practice copy, another branch's.",
        SettingsReach.YouOnThisPc)
    {
        Holds = ["Open Now", "New Empty Database"],
    };

    public static SettingsPage StartOver { get; } = new(
        "Reset Database", SettingsGroup.Data, typeof(StartOver), "Empties the database, as a new one is.", SettingsReach.Everyone)
    {
        Holds = ["Reset", "Delete everything"],
        ClearsData = true,
    };

    public static SettingsPage About { get; } = new(
        "About", SettingsGroup.About, typeof(AboutApp), "The application's version, and the database and servers it uses.", SettingsReach.ThisPc)
    {
        Holds = ["Version", "PostgreSQL", "Server address"],
    };

    /// <summary>Every page, in the order they're listed: an entry is where the first of its pages is.</summary>
    public static IReadOnlyList<SettingsPage> All { get; } =
    [
        Company, Printing,
        Costing, MonthlyCosts,
        MaterialCategories, ProductCategories, ProductTags, RecipeRoles, UnitsOfMeasure,
        Keyboard,
        Mms,
        PasswordAndLock,
        Backups, Databases, StartOver,
        About,
    ];
}
