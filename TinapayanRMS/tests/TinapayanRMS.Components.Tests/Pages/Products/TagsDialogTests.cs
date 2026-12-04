using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor.DropDowns;
using TinapayanRMS.Components.Pages.Products;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Products;

namespace TinapayanRMS.Components.Tests.Pages.Products;

/// <summary>The Products list's Add Tags and Remove Tags dialog.</summary>
public class TagsDialogTests
{
    // The box gives null, not an empty array, once its last chip is taken off: the dialog drew its Add button from it,
    // and the screen fell to its error panel (2026-12-04).
    [Test]
    public async Task Taking_off_the_last_tag_picked_leaves_Add_disabled_and_Cancel_answers_nothing()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var products = context.Services.GetRequiredService<ProductsState>();
        var dialog = context.Render<TagsDialog>(p => p.Add(d => d.ListTags, products.ListTags));

        Task<IReadOnlyList<int>?> answer = null!;
        await dialog.InvokeAsync(() => { answer = dialog.Instance.AskAsync(new TagsRequest("Add Tags", "Tags for 2 products.", "Add", null)); });
        await dialog.WaitForAssertionAsync(() => dialog.FindComponent<SfMultiSelect<int[], ProductTag>>().Should().NotBeNull());

        var box = dialog.FindComponent<SfMultiSelect<int[], ProductTag>>();
        await dialog.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync([7]));
        await dialog.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync(null));

        await dialog.WaitForAssertionAsync(() =>
            dialog.FindAll("button").Single(b => b.TextContent.Trim() == "Add").HasAttribute("disabled").Should().BeTrue());
        await dialog.FindAll("button").Single(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());
        (await answer).Should().BeNull();
    }
}
