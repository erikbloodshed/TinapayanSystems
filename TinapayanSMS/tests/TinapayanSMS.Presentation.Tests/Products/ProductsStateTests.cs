using AwesomeAssertions;
using Serilog;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.Products;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.Products;

/// <summary>
/// The Products view: a new product saved and listed, one on no order deleted once confirmed, and one on an order kept,
/// the refusal saying to untick Active instead.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_new_product_is_saved_and_listed_under_its_category() => UiThread.RunAsync(async () =>
    {
        await AddShopAsync();
        var view = await OpenAsync();
        var form = view.Form!;
        (form.Code, form.Name, form.Category, form.Unit, form.Price) = ("PAN-002", " Pan de Coco ", "Breads", "pc", 8m);

        await form.SaveCommand.ExecuteAsync();

        (form.ErrorMessage, form.SuccessMessage, form.TabTitle, form.HasUnsavedChanges).Should().Be(
            ((string?)null, "Pan de Coco was saved.", "Pan de Coco", false));
        view.List.Rows.Select(p => p.Name).Should().Contain("Pan de Coco");
        view.Categories.Should().Equal("Breads", "Pastries");
    });

    [Test]
    public Task A_product_on_no_order_is_deleted_once_confirmed_and_one_on_an_order_stays() => UiThread.RunAsync(async () =>
    {
        var (pandesal, ensaymada, business, _) = await AddShopAsync();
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

        onAnOrder.Should().Be("Pandesal is on an order, so it stays. Untick Active instead, and it's no longer offered for new orders.");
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
        var view = new ProductsState(new ProductRepository(CreateDbContextFactory()), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.List.Rows.Count > 0);
        return view;
    }
}
