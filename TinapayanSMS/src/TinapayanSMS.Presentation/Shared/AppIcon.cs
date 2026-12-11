namespace TinapayanSMS.Presentation.Shared;

/// <summary>
/// The app's icons, by what each stands for. A screen state names one (a menu item's, a tree row's, a tab's); the screens
/// draw it from Syncfusion's own icons (TinapayanSMS.Components' AppIcons, which picks the icon for each), so an action
/// shows the same icon wherever it's offered. TinapayanRMS's, with TinapayanSMS's screens and actions in place of its own.
/// </summary>
public enum AppIcon
{
    Add,
    Save,
    Undo,
    Redo,
    Apply,
    Delete,

    /// <summary>Removes a line from a table, as against Delete, which deletes a record.</summary>
    Remove,
    Cancel,
    Edit,
    Rename,
    Copy,
    MoveUp,
    MoveDown,

    Settings,
    Columns,
    Print,

    /// <summary>Goes back to an earlier version, or to a backup.</summary>
    Restore,
    Folder,
    FolderOpen,
    ExportToExcel,
    ExportToPdf,

    // The screens, as the activity bar shows them.
    SalesOrders,
    Customers,
    Products,
    Reports,


    /// <summary>Reads a screen's lists again.</summary>
    Refresh,

    /// <summary>A folder open on its rows, as its expander shows it.</summary>
    Expanded,

    /// <summary>A folder closed, as its expander shows it.</summary>
    Collapsed,
    ExpandAll,
    CollapseAll,

    /// <summary>The row being edited, as a table's row header marks it.</summary>
    CurrentRow,

    /// <summary>Where a row is dragged by to move it.</summary>
    DragHandle,
    Search,
    Warning,
    Back,
    Forward,
    Download,
    Upload,

    /// <summary>The title bar's Lock, which puts the sign-in panel over the window (AppLock).</summary>
    Lock,
    Cut,
    Paste,
}
