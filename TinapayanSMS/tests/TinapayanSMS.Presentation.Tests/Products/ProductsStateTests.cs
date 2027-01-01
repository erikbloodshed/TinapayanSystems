using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.Products;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.Products;

/// <summary>
/// The Products view: a new product saved and listed, one on no order deleted once confirmed, and one on an order kept,
/// the refusal saying to untick Active instead; a new product's code taken from its category's code format as the
/// category is picked, and a saved one's kept.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Picking_a_category_gives_a_new_product_the_next_code_of_its_format() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await SetCodeFormatAsync("Breads", "PAN-###");
        await SetCodeFormatAsync("Pastries", "PAS-####");
        var view = await OpenAsync();
        var form = view.Form!;

        PickCategory(view, "Breads");
        var inBreads = form.Code;
        PickCategory(view, "Pastries");
        var inPastries = form.Code;
        form.Code = "PAS-CUSTOM";
        PickCategory(view, "Breads");

        // Pandesal is PAN-001 and Ensaymada PAS-001: each format's next number is the one after its highest.
        (inBreads, inPastries).Should().Be(("PAN-002", "PAS-0002"));
        (form.Code, form.Category).Should().Be(("PAS-CUSTOM", "Breads"), "a code typed over is the user's own");
    });

    [Test]
    public Task A_categorys_whole_name_typed_gives_a_new_product_its_code_at_once() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await SetCodeFormatAsync("Breads", "PAN-###");
        var view = await OpenAsync();
        var form = view.Form!;
        form.CategoryPicker.Begin();

        form.CategoryPicker.Type("Bre");
        var partway = (form.Category, form.Code);
        form.CategoryPicker.Type("breads");

        partway.Should().Be((string.Empty, string.Empty), "part of a name picks nothing until the picker is left");
        (form.Category, form.Code).Should().Be(("Breads", "PAN-002"));
    });

    [Test]
    public Task The_category_list_shows_the_code_each_would_give_a_new_product_only() => UiThread.RunAsync(async () =>
    {
        var (pandesal, _, _, _) = await AddBusinessAsync();
        await SetCodeFormatAsync("Breads", "PAN-###");
        await SetCodeFormatAsync("Pastries", "PAS-###");
        var view = await OpenAsync();
        var form = view.Form!;
        string?[] CodesListed() => [.. form.Categories.Select(form.CodeIfPicked)];

        var forNew = CodesListed();
        form.Code = "MINE-1";
        var typedOver = CodesListed();
        view.OpenRecord(pandesal.Id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == pandesal.Id);
        form = view.Form!;
        var forSaved = CodesListed();

        forNew.Should().Equal("PAN-002", "PAS-002");
        typedOver.Should().Equal([null, null], "a code typed over stays as it is whichever category is selected");
        forSaved.Should().Equal([null, null], "a saved product keeps its code in another category");
    });

    [Test]
    public Task A_saved_product_keeps_its_code_in_another_category() => UiThread.RunAsync(async () =>
    {
        var (pandesal, _, _, _) = await AddBusinessAsync();
        await SetCodeFormatAsync("Pastries", "PAS-####");
        var view = await OpenAsync();
        view.OpenRecord(pandesal.Id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == pandesal.Id);

        PickCategory(view, "Pastries");

        (view.Form!.Code, view.Form!.Category).Should().Be(("PAN-001", "Pastries"));
    });

    [Test]
    public Task A_category_typed_that_isnt_one_is_added_with_the_code_format_asked_for() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await OpenAsync();
        var form = view.Form!;
        TextPromptRequest? asked = null;
        using var answer = form.AskText.RegisterHandler(ask =>
        {
            asked = ask.Input;
            ask.SetOutput("CKS-###");
        });

        form.CategoryPicker.Begin();
        form.CategorySearchText = "Cookies";
        await form.CategoryPicker.CommitAsync();

        (asked?.Label, asked?.InitialValue).Should().Be(("Code Format", "COO-####"));
        (form.Category, form.Code, form.SuccessMessage).Should().Be(("Cookies", "CKS-001", "Cookies was added."));
        view.Categories.Select(c => (c.Name, c.CodeFormat)).Should().Contain(("Cookies", "CKS-###"));
    });

    [Test]
    public Task A_new_products_code_moves_on_when_another_takes_it_meanwhile() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await SetCodeFormatAsync("Breads", "PAN-###");
        var view = await OpenAsync();
        var form = view.Form!;
        PickCategory(view, "Breads");
        form.Name = "Pan de Coco";

        // Another PC saves a product with the code this one was given.
        await AddProductAsync("PAN-002", "Monay", 6m);
        await view.LoadCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();

        (form.ErrorMessage, form.Code).Should().Be(((string?)null, "PAN-003"));
    });

    /// <summary>Picks the category named <paramref name="name"/> in the form's Category picker, as its list does.</summary>
    private static void PickCategory(ProductsState view, string name)
    {
        var form = view.Form!;
        form.CategoryPicker.Begin();
        form.CategoryPicker.Pick(form.Categories.Single(c => c.Name == name));
    }

    [Test]
    public Task A_new_product_is_saved_and_listed_under_its_category() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await OpenAsync();
        var form = view.Form!;
        (form.Code, form.Name, form.Category, form.Unit, form.Price) = ("PAN-002", " Pan de Coco ", "Breads", "pc", 8m);

        await form.SaveCommand.ExecuteAsync();

        (form.ErrorMessage, form.SuccessMessage, form.TabTitle, form.HasUnsavedChanges).Should().Be(
            ((string?)null, "Pan de Coco was saved.", "Pan de Coco", false));
        view.List.Rows.Select(p => p.Name).Should().Contain("Pan de Coco");
        view.Categories.Select(c => c.Name).Should().Equal("Breads", "Pastries");
    });

    [Test]
    public Task A_product_on_no_order_is_deleted_once_confirmed_and_one_on_an_order_stays() => UiThread.RunAsync(async () =>
    {
        var (pandesal, ensaymada, business, _) = await AddBusinessAsync();
        await new SalesOrderRepository(CreateDbContextFactory(), new TestClock(new DateTime(2026, 12, 7, 9, 0, 0))).SaveAsync(
            new SalesOrder
            {
                CustomerId = business.Id, Status = SalesOrderStatus.Confirmed, OrderDate = new DateOnly(2026, 12, 7), NeededOn = new DateOnly(2026, 12, 7),
                VatPercent = 12m, ScPwdDiscountPercent = 20m,
                Lines = [new SalesOrderLine { SortOrder = 1, ProductId = pandesal.Id, ProductCode = pandesal.Code, ProductName = pandesal.Name, Unit = "pc", IsVatable = true, Quantity = 1m, UnitPrice = 5m }],
            },
            Cancellation);
        var view = await OpenAsync();

        var onAnOrder = await DeleteAsync(view, pandesal.Id);
        var onNone = await DeleteAsync(view, ensaymada.Id);

        onAnOrder.Should().Be("Pandesal is on an order, so it stays. Clear Active instead, and it is no longer offered for new orders.");
        onNone.Should().BeNull();
        view.List.Rows.Select(p => p.Name).Should().Equal("Pandesal");
    });

    /// <summary>Opens the product, asks Delete and answers Yes; what the form said went wrong, if anything.</summary>
    private static async Task<string?> DeleteAsync(ProductsState view, int id)
    {
        view.OpenRecord(id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == id);
        var form = view.Form!;
        using var yes = form.ConfirmDelete.RegisterHandler(ask => ask.SetOutput(true));
        await form.DeleteCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return form.ErrorMessage;
    }

    private async Task<ProductsState> OpenAsync()
    {
        var factory = CreateDbContextFactory();
        var view = new ProductsState(new ProductRepository(factory), new ProductCategoryRepository(factory), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.List.Rows.Count > 0);
        return view;
    }
}
