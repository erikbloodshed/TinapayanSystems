using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Products;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Product Tags table (what every table shares is ProductCategoriesStateTests'): a tag renamed or added is saved,
/// a name taken in another case is refused, and Save asks before deleting, which takes the tag off its products.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class ProductTagsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductTagEditor CreateEditor() =>
        new(new ProductTagRepository(CreateDbContextFactory()), new ProductTagValidator(), CreateUnitOfWork());

    private ProductTagsState CreateState(List<string> asked)
    {
        var state = new ProductTagsState(CreateEditor(), new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked.Add(context.Input);
            context.SetOutput(true);
        });
        return state;
    }

    [Test]
    public Task A_tag_is_renamed_added_and_deleted_in_one_Save_which_asks_before_deleting() => UiThread.RunAsync(async () =>
    {
        var pandesalId = await AddProductAsync("Pandesal");
        var spare = await CreateEditor().AddAsync("Spare", Cancellation);
        var holiday = await CreateEditor().AddAsync("Holiday", Cancellation);
        await new ProductTagRepository(CreateDbContextFactory()).SetTagsAsync(pandesalId, [spare.Id, holiday.Id], Cancellation);
        List<string> asked = [];
        var state = CreateState(asked);
        await state.LoadCommand.ExecuteAsync();
        state.Rows.Select(r => r.Name).Should().Equal("Holiday", "Spare");

        state.SelectedRow = state.Rows.Single(r => r.Name == "Spare");
        await state.RemoveCommand.ExecuteAsync();
        state.Rows.Single(r => r.Name == "Holiday").Name = "Christmas";
        var row = state.NewRow();
        row.Name = "Best seller";
        state.Rows.Add(row);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Product tags saved.");
        asked.Should().Equal("Delete the 'Spare' tag? Its products lose the tag. This cannot be undone.");
        state.Rows.Select(r => r.Name).Should().Equal("Best seller", "Christmas");
        (await new ProductTagRepository(CreateDbContextFactory()).GetLinksAsync(Cancellation)).Select(l => l.TagId)
            .Should().Equal([holiday.Id], "the deleted tag is off the product, the renamed one still on it");
    });

    [Test]
    public async Task A_tag_typed_in_is_refused_when_another_has_its_name_in_any_case()
    {
        await CreateEditor().AddAsync("Holiday", Cancellation);

        var act = () => CreateEditor().AddAsync(" holiday ", Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("There is already a tag named 'holiday'. Each tag needs a name of its own.");
    }
}
