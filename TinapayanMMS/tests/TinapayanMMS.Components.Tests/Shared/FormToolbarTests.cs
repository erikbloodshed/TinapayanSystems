using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;

namespace TinapayanMMS.Components.Tests.Shared;

/// <summary>FormToolbar: one order of a form's buttons, its own last, and none for a command it isn't given.</summary>
public class FormToolbarTests
{
    private static readonly ScreenCommand Any = ScreenCommand.Of(() => { });

    [Test]
    public async Task The_buttons_come_in_one_order_the_forms_own_last()
    {
        await using var context = AppServices.NewContext();
        var bar = context.Render<FormToolbar>(p => p
            .Add(b => b.Delete, Any).Add(b => b.Revert, Any).Add(b => b.Redo, Any).Add(b => b.Undo, Any).Add(b => b.Save, Any).Add(b => b.Copy, Any)
            .Add(b => b.Excel, new ExcelTable("PO-2026-0001", "Lines", _ => [], IsEmpty: false)).Add(b => b.OnPrint, EventCallback.Factory.Create(this, () => { })).AddChildContent("<button>Post</button>"));

        Names(bar).Should().Equal("Print", "Export to Excel", "Copy to New", "Save (Ctrl+S)", "Undo (Ctrl+Z)", "Redo (Ctrl+Y)", "Revert", "Delete", "Post");
    }

    [Test]
    public async Task A_command_not_given_has_no_button()
    {
        await using var context = AppServices.NewContext();

        Names(context.Render<FormToolbar>(p => p.Add(b => b.Undo, Any))).Should().Equal("Undo (Ctrl+Z)");
    }

    // Every form's buttons are this bar's, or the order would be each one's own.
    [Test]
    public void Every_form_with_a_Save_and_an_Undo_has_it()
    {
        var pages = Path.Combine(RepositoryRoot(), "src", "TinapayanMMS.Components", "Pages");

        Directory.EnumerateFiles(pages, "*.razor", SearchOption.AllDirectories)
            .Where(page => File.ReadAllText(page).Contains("AppIcon.Undo", StringComparison.Ordinal))
            .Select(Path.GetFileName).Should().BeEmpty();
    }

    [Test]
    [Arguments("<ExportTableButton", "a form's Excel is among its buttons, never under a table")]
    [Arguments("figure-tile", "a form says what it is as text, in its FormHeader")]
    public void No_page_has(string markup, string because)
    {
        var pages = Path.Combine(RepositoryRoot(), "src", "TinapayanMMS.Components", "Pages");

        Directory.EnumerateFiles(pages, "*.razor", SearchOption.AllDirectories)
            .Where(page => File.ReadAllText(page).Contains(markup, StringComparison.Ordinal))
            .Select(Path.GetFileName).Should().BeEmpty(because);
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TinapayanMMS.slnx")))
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }

    private static string?[] Names(IRenderedComponent<FormToolbar> bar) =>
        [.. bar.FindAll("button").Select(button => button.GetAttribute("data-title") ?? button.TextContent.Trim())];
}
