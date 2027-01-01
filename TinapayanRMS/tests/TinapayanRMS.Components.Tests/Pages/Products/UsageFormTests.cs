using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.Components.Pages.Products;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.Products;

namespace TinapayanRMS.Components.Tests.Pages.Products;

/// <summary>A product's section form: its tables start at their first line as a section shows, and only then (which is another: SectionShownTests).</summary>
public class UsageFormTests
{
    [Test]
    public async Task A_section_starts_at_the_top_and_stays_where_its_scrolled_while_its_typed_into()
    {
        await using var context = AppServices.NewContext();
        var form = context.Services.GetRequiredService<ProductsState>().Form!;
        await form.Recipe.AddUsageCommand.ExecuteAsync(UsageFormMode.New);
        var section = context.Render<UsageForm>(parameters => parameters.Add(p => p.State, form));
        section.Find("#usage-lines").ClassList.Should().Contain("form-lines");
        Scrolls().Should().ContainSingle().Which.Should().Equal("recipe-form", "usage-lines", "usage-add-in-lines");

        form.UsageForm.EditingUsageName = "Topping";
        section.Render();
        Scrolls().Should().ContainSingle("it is the same section, typed into");

        List<object?[]> Scrolls() => [.. context.JSInterop.Invocations["tinapayan.scrollToTop"].Select(i => i.Arguments.ToArray())];
    }
}
