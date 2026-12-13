using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.RawMaterials;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Suppliers table (what every table shares is ProductCategoriesStateTests'): a supplier renamed or added is
/// saved, a name taken in another case is refused, and one a price still names isn't deleted: the Save says why and
/// changes nothing.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class SuppliersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private SupplierEditor CreateEditor() =>
        new(new SupplierRepository(CreateDbContextFactory()), new SupplierValidator(), CreateUnitOfWork());

    private SuppliersState CreateState(List<string> asked)
    {
        var state = new SuppliersState(CreateEditor(), new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked.Add(context.Input);
            context.SetOutput(true);
        });
        return state;
    }

    [Test]
    public Task A_supplier_is_renamed_added_and_deleted_in_one_Save_which_asks_before_deleting() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().AddAsync("Spare", Cancellation);
        await CreateEditor().AddAsync("Mill A", Cancellation);
        List<string> asked = [];
        var state = CreateState(asked);
        await state.LoadCommand.ExecuteAsync();
        state.Rows.Select(r => r.Name).Should().Equal("Mill A", "Spare");

        state.SelectedRow = state.Rows.Single(r => r.Name == "Spare");
        await state.RemoveCommand.ExecuteAsync();
        state.Rows.Single(r => r.Name == "Mill A").Name = "Mill A Corporation";
        var row = state.NewRow();
        row.Name = "Divisoria Trading";
        state.Rows.Add(row);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Suppliers saved.");
        asked.Should().Equal("Delete the supplier 'Spare'? This can't be undone.");
        state.Rows.Select(r => r.Name).Should().Equal("Divisoria Trading", "Mill A Corporation");
    });

    [Test]
    public Task A_supplier_a_price_names_isnt_deleted_and_nothing_in_that_Save_is() => UiThread.RunAsync(async () =>
    {
        var millId = await SupplierIdAsync("Mill A");
        await using (var dbContext = CreateDbContext())
        {
            var flour = new RawMaterial
            {
                Name = "Flour", Category = new RawMaterialCategory { Name = "Dry goods" }, Source = RawMaterialSource.Purchased, CostPerBaseUnit = 0.05m,
            };
            dbContext.RawMaterials.Add(flour);
            await dbContext.SaveChangesAsync(Cancellation);
            dbContext.RawMaterialBrandPrices.Add(new RawMaterialBrandPrice { RawMaterialId = flour.Id, SupplierId = millId, Price = 0.05m });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        List<string> asked = [];
        var state = CreateState(asked);
        await state.LoadCommand.ExecuteAsync();
        state.SelectedRow = state.Rows.Single();
        await state.RemoveCommand.ExecuteAsync();
        var row = state.NewRow();
        row.Name = "Divisoria Trading";
        state.Rows.Add(row);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().StartWith("'Mill A' is the supplier of 1 price. Rename it instead");
        (await CreateEditor().GetAllAsync(Cancellation)).Select(s => s.Name).Should().Equal(["Mill A"], "the Save is all or nothing");
    });

    [Test]
    public async Task A_supplier_typed_in_is_refused_when_another_has_its_name_in_any_case()
    {
        await CreateEditor().AddAsync("Mill A", Cancellation);

        var act = () => CreateEditor().AddAsync(" mill a ", Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("There's already a supplier named 'mill a'. Each supplier needs a name of its own.");
    }
}
