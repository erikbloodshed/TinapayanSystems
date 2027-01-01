using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Settings;

namespace TinapayanSMS.Components.Pages.Settings;

/// <summary>Settings' pages, in the groups every app's Settings has (the repository's docs/adr/0013-settings-in-groups.md).</summary>
public static class SettingsPages
{
    public static SettingsPage SalesAndDates { get; } = new(
        "Sales and Dates", SettingsGroup.Business, typeof(Sales), "The rates a new sales order starts with, and how dates are written.", SettingsReach.Everyone)
    {
        Holds = ["VAT Rate %", "SC/PWD Discount %", "Senior Citizen discount", "Date Format"],
    };

    public static SettingsPage Printing { get; } = new(
        "Printing", SettingsGroup.Business, typeof(Printing), "The paper, the business's heading, and what is on each printout.", SettingsReach.Everyone)
    {
        Holds = ["Paper", "Orientation", "Margins", "Business Name", "Address Line", "Logo", "Footer Note", "Type Size", "Export to PDF"],
    };

    public static SettingsPage ProductCategories { get; } = new(
        "Product Categories", SettingsGroup.Lists, typeof(ProductCategories), "What products are filed under, and the codes new ones get.", SettingsReach.Everyone)
    {
        Holds = ["Code Format"],
    };

    public static SettingsPage Keyboard { get; } = new(
        "Keyboard", SettingsGroup.Personal, typeof(Keyboard), "Work the application from the keyboard, as the Vim editor is.", SettingsReach.YouOnThisPc)
    {
        Holds = ["Vim keys"],
    };

    public static SettingsPage PasswordAndLock { get; } = new(
        "Password and Lock", SettingsGroup.System, typeof(Security), "The application's password, and when the window locks itself.", SettingsReach.Everyone)
    {
        Holds = ["Security", "Change Password", "Auto-Lock"],
    };

    public static SettingsPage Backups { get; } = new(
        "Backups", SettingsGroup.System, typeof(DatabaseBackups), "Copies of all of the application's data, taken each day and when you ask.", SettingsReach.ThisPc)
    {
        Holds = ["Back Up Now", "Also Copy To", "Restore", "Restore from File"],
    };

    public static SettingsPage About { get; } = new(
        "About", SettingsGroup.System, typeof(AboutApp), "The application's version, and the database and servers it uses.", SettingsReach.ThisPc)
    {
        Holds = ["Version", "PostgreSQL", "Server address"],
    };

    /// <summary>Every page, in the order its group lists it.</summary>
    public static IReadOnlyList<SettingsPage> All { get; } = [SalesAndDates, Printing, ProductCategories, Keyboard, PasswordAndLock, Backups, About];
}
