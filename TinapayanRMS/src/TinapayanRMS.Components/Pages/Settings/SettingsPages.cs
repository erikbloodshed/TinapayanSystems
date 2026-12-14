using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Settings;

namespace TinapayanRMS.Components.Pages.Settings;

/// <summary>Settings' pages, in the groups every app's Settings has (the repository's docs/adr/0013-settings-in-groups.md).</summary>
public static class SettingsPages
{
    public static SettingsPage Costing { get; } = new(
        "Costing", SettingsGroup.Shop, typeof(CostingDefaults),
        "What a new product's costing starts with, and the rates every product is priced with.", SettingsReach.Everyone)
    {
        Holds =
        [
            "New Products In", "Labor %", "Overhead %", "Administrative %", "Markup %", "Cost Buffer %", "VAT %", "Wastage %", "Price Rounding",
            "Warn Below %", "Recalculate Costs",
        ],
    };

    public static SettingsPage Printing { get; } = new(
        "Printing", SettingsGroup.Shop, typeof(Printing),
        "The paper, the shop's heading, and what's on each printout.", SettingsReach.Everyone)
    {
        Holds = ["Paper", "Orientation", "Margins", "Shop Name", "Address Line", "Logo", "Note at the Foot", "Type Size", "Export to PDF"],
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

    public static SettingsPage Suppliers { get; } = new(
        "Suppliers", SettingsGroup.Lists, typeof(Suppliers), "Who the shop buys raw materials from.", SettingsReach.Everyone);

    public static SettingsPage UnitsOfMeasure { get; } = new(
        "Units of Measure", SettingsGroup.Lists, typeof(UnitsOfMeasure), "The units recipes and prices are measured in.", SettingsReach.Everyone);

    public static SettingsPage Keyboard { get; } = new(
        "Keyboard", SettingsGroup.Personal, typeof(Keyboard), "Work the app from the keyboard, as the Vim editor is.", SettingsReach.YouOnThisPc)
    {
        Holds = ["Vim keys"],
    };

    public static SettingsPage Mms { get; } = new(
        "TinapayanMMS", SettingsGroup.Connections, typeof(MmsServer), "Where this PC reads the warehouse's prices from.", SettingsReach.YouOnThisPc)
    {
        Holds = ["MMS Server", "Address", "Key", "Fingerprint"],
    };

    public static SettingsPage PasswordAndLock { get; } = new(
        "Password and Lock", SettingsGroup.System, typeof(Security), "The app's password, and when the window locks itself.", SettingsReach.Everyone)
    {
        Holds = ["Security", "Change Password", "Auto-Lock"],
    };

    public static SettingsPage Backups { get; } = new(
        "Backups", SettingsGroup.System, typeof(DatabaseBackups), "Copies of all of the app's data, taken each day and when you ask.", SettingsReach.ThisPc)
    {
        Holds = ["Back Up Now", "Also Copy To", "Restore", "Restore from File", "Restore as New Database"],
    };

    public static SettingsPage Databases { get; } = new(
        "Databases", SettingsGroup.System, typeof(Databases), "Which set of data the app works in: the shop's own, a practice copy, another branch's.",
        SettingsReach.YouOnThisPc)
    {
        Holds = ["Open Now", "New Empty Database"],
    };

    public static SettingsPage StartOver { get; } = new(
        "Start Over", SettingsGroup.System, typeof(StartOver), "Empties the database, as a new one is.", SettingsReach.Everyone)
    {
        Holds = ["Reset", "Delete everything"],
        ClearsData = true,
    };

    public static SettingsPage About { get; } = new(
        "About", SettingsGroup.System, typeof(AboutApp), "The app's version, and the database and servers it uses.", SettingsReach.ThisPc)
    {
        Holds = ["Version", "PostgreSQL", "Server address"],
    };

    /// <summary>Every page, in the order its group lists it.</summary>
    public static IReadOnlyList<SettingsPage> All { get; } =
    [
        Costing, Printing,
        MaterialCategories, ProductCategories, ProductTags, RecipeRoles, Suppliers, UnitsOfMeasure,
        Keyboard,
        Mms,
        PasswordAndLock, Backups, Databases, StartOver, About,
    ];
}
