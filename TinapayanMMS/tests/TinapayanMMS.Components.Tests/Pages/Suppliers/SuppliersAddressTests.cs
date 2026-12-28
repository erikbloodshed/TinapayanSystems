using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using SuppliersPage = TinapayanMMS.Components.Pages.Suppliers.Suppliers;

namespace TinapayanMMS.Components.Tests.Pages.Suppliers;

/// <summary>A supplier's own address (Find, a link, Back): it opens them, and never over what's typed on another.</summary>
public class SuppliersAddressTests
{
    [Test]
    public async Task The_address_stops_naming_a_supplier_once_another_is_in_the_form()
    {
        await using var context = NewContext();
        var (page, state) = Open(context, 1);
        state.Name.Should().Be("Mills Co");
        Address(context).Should().Be("suppliers/1");

        await page.InvokeAsync(() => state.NewCommand.ExecuteAsync());

        await page.WaitForAssertionAsync(() => Address(context).Should().Be("suppliers"));
    }

    [Test]
    public async Task Another_suppliers_address_opens_them_over_the_one_shown_last()
    {
        await using var context = NewContext();
        Open(context, 1).Page.Instance.Dispose();

        var (page, state) = Open(context, 2);

        await page.WaitForAssertionAsync(() => state.Name.Should().Be("Bakers Supply"));
        Address(context).Should().Be("suppliers/2");
    }

    [Test]
    public async Task Opening_a_supplier_asks_about_the_one_being_typed_and_Cancel_keeps_it()
    {
        await using var context = NewContext();
        var questions = context.Services.GetRequiredService<Confirmations>();
        context.Services.GetRequiredService<SuppliersState>().Name = "Typed Co";

        var (page, state) = Open(context, 2);
        await page.WaitForAssertionAsync(() => questions.Question.Should().Be("Save changes to Typed Co?"));
        await page.InvokeAsync(() => questions.Answer(UnsavedChangesAnswer.Cancel));

        await page.WaitForAssertionAsync(() => Address(context).Should().Be("suppliers"));
        (state.Name, state.Picked).Should().Be(("Typed Co", null));
    }

    [Test]
    public async Task Not_saving_opens_the_supplier_asked_for()
    {
        await using var context = NewContext();
        var questions = context.Services.GetRequiredService<Confirmations>();
        context.Services.GetRequiredService<SuppliersState>().Name = "Typed Co";

        var (page, state) = Open(context, 2);
        await page.WaitForAssertionAsync(() => questions.Question.Should().NotBeNull());
        await page.InvokeAsync(() => questions.Answer(UnsavedChangesAnswer.DontSave));

        await page.WaitForAssertionAsync(() => state.Name.Should().Be("Bakers Supply"));
        Address(context).Should().Be("suppliers/2");
    }

    [Test]
    public async Task Save_and_Excel_are_over_the_form_and_Excel_waits_for_a_tab_with_a_table()
    {
        await using var context = NewContext();
        var (page, state) = Open(context, 1);
        AngleSharp.Dom.IElement Excel() => page.Find(".supplier-form > .header-title-row [data-title='Export to Excel']");
        page.FindAll(".supplier-form > .header-title-row button").Should().HaveCount(2);
        Excel().HasAttribute("disabled").Should().BeTrue("Information has no table");

        await page.InvokeAsync(() =>
        {
            state.Products.ReplaceWith([new SupplierCatalogLine(4, "Flour", 1250m, "sk", new DateOnly(2026, 12, 22))]);
            state.SelectedTab = 1;
        });
        await page.WaitForAssertionAsync(() => Excel().HasAttribute("disabled").Should().BeFalse());
        await page.InvokeAsync(() => state.SelectedTab = 2);
        await page.WaitForAssertionAsync(() => Excel().HasAttribute("disabled").Should().BeTrue("nothing was ordered from them"));
    }

    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<ISupplierEditor>(new TwoSuppliers());
        context.Services.AddSingleton(StandInServer.Of<IItemQueries>());
        context.Services.AddSingleton(StandInServer.Of<ITaxingSchemeEditor>());
        return context.RenderingAsTheWebView();
    }

    private static (IRenderedComponent<SuppliersPage> Page, SuppliersState State) Open(BunitContext context, int id)
    {
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(FormattableString.Invariant($"suppliers/{id}"));
        return (context.Render<SuppliersPage>(p => p.Add(s => s.Id, id)), context.Services.GetRequiredService<SuppliersState>());
    }

    private static string Address(BunitContext context)
    {
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        return navigation.ToBaseRelativePath(navigation.Uri);
    }

    private sealed class TwoSuppliers : ISupplierEditor
    {
        public Task<IReadOnlyList<SupplierDetail>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SupplierDetail>>([Named(1, "Mills Co"), Named(2, "Bakers Supply")]);

        public Task<IReadOnlyList<SupplierOrder>> GetOrdersAsync(int supplierId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SupplierOrder>>([]);

        public Task<int> SaveAsync(SupplierSaveRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        private static SupplierDetail Named(int id, string name) => new(id, name, null, null, null, null, null, null, null, null, true, new DateTime(2026, 12, 1));
    }
}
