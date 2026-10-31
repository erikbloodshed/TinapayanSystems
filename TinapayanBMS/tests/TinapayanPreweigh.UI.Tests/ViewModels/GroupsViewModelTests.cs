using System.Reactive.Linq;
using AwesomeAssertions;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>
/// The Groups screen against a real database, RMS stood in for: the groups' own form, a category's group, and an
/// ingredient's own group.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class GroupsViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int FlourCategory = 1, LiquidsCategory = 2, SugarsCategory = 3;
    private const int BreadFlour = 101, CakeFlour = 102, Water = 103, Sugar = 104;

    private readonly FakeRmsRecipeSource _rms = new();

    private ComponentGroup _main = null!, _dry = null!, _wet = null!;

    /// <summary>Main, Dry and Wet (12 hours); flour goes in Main by its category; sugar and liquids have no category group.</summary>
    private async Task AddShopAsync()
    {
        _main = await AddGroupAsync("Main", 0);
        _dry = await AddGroupAsync("Dry", 1);
        _wet = await AddGroupAsync("Wet", 2, useByHours: 12);

        _rms.Categories.AddRange([new(FlourCategory, "Flour", "Ingredient"), new(LiquidsCategory, "Liquids", "Ingredient"), new(SugarsCategory, "Sugars", "Ingredient")]);
        _rms.Ingredients.AddRange(
        [
            new(BreadFlour, "Bread Flour", FlourCategory, "Flour", "Purchased"),
            new(CakeFlour, "Cake Flour", FlourCategory, "Flour", "Purchased"),
            new(Water, "Water", LiquidsCategory, "Liquids", "Purchased"),
            new(Sugar, "Sugar", SugarsCategory, "Sugars", "Purchased"),
        ]);
        await Assignments().SetAsync(AssignmentKey.ForCategory(FlourCategory), _main.Id, "Flour", Cancellation);
        await SyncAsync(_rms);
    }

    private GroupAssignmentRepository Assignments() => new(CreateDbContextFactory());

    private GroupsViewModel CreateViewModel(bool confirm = true)
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        var factory = CreateDbContextFactory();
        var viewModel = new GroupsViewModel(new RecipeCopyRepository(factory), new ComponentGroupRepository(factory), new GroupAssignmentRepository(factory), new LoggerConfiguration().CreateLogger());
        viewModel.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(confirm));
        return viewModel;
    }

    private static IngredientRow Ingredient(GroupsViewModel viewModel, int id) => viewModel.Ingredients.Single(i => i.Id == id);

    [Fact]
    public async Task OpenByName_puts_the_group_a_name_means_best_in_the_form_as_the_Vim_command_line_asks()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.OpenByName("we").Should().BeTrue();

        viewModel.SelectedGroup!.Name.Should().Be("Wet");
        viewModel.FormTitle.Should().Be("Edit Wet");
        viewModel.OpenByName("filling").Should().BeFalse();
        viewModel.FormTitle.Should().Be("Edit Wet");
    }

    [Fact]
    public async Task The_groups_categories_and_ingredients_are_listed_with_where_each_ingredient_goes()
    {
        await AddShopAsync();
        await Assignments().SetAsync(AssignmentKey.ForMixLine(77, Sugar), _wet.Id, "Ube Syrup: Sugar", Cancellation);
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Groups.Select(g => (g.Name, g.UseByText)).Should().Equal(("Main", "Keeps"), ("Dry", "Keeps"), ("Wet", "12 hours"));
        viewModel.Categories.Select(c => (c.Name, c.IngredientCount, c.GroupId)).Should().Equal(
            ("Flour", 2, _main.Id), ("Liquids", 1, GroupOption.NoneId), ("Sugars", 1, GroupOption.NoneId));
        viewModel.Ingredients.Select(i => (i.Name, i.GoesIn, i.FromText, i.MixExceptionsText)).Should().Equal(
            ("Bread Flour", "Main", "Its category", ""),
            ("Cake Flour", "Main", "Its category", ""),
            ("Sugar", "Unassigned", "Nothing yet", "1 mix"),
            ("Water", "Unassigned", "Nothing yet", ""));
        viewModel.IngredientCountText.Should().Be("4 ingredients · 2 unassigned");
        viewModel.CategoryOptions.Select(o => o.Name).Should().Equal("No group", "Main", "Dry", "Wet");
        viewModel.IngredientOptions.Select(o => o.Name).Should().Equal("Its category's", "Main", "Dry", "Wet");
    }

    [Fact]
    public async Task A_new_group_is_saved_next_in_order_and_picked()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        viewModel.EditingSortOrder.Should().Be(3, "the form opens on a new group, next after the groups loaded");

        await viewModel.NewCommand.Execute();
        viewModel.EditingSortOrder.Should().Be(3);
        viewModel.EditingName = "  Filling ";
        viewModel.EditingUseByHours = 24;
        await viewModel.SaveCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("Filling was saved.");
        viewModel.Groups.Select(g => g.Name).Should().Equal("Main", "Dry", "Wet", "Filling");
        viewModel.SelectedGroup!.Should().Match<GroupRow>(g => g.Name == "Filling" && g.UseByHours == 24);
        viewModel.FormTitle.Should().Be("Edit Filling");
        viewModel.CategoryOptions.Select(o => o.Name).Should().EndWith("Filling");
    }

    [Fact]
    public async Task Editing_a_group_saves_its_order_and_use_by_and_renames_it_everywhere()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.SelectedGroup = viewModel.Groups.Single(g => g.Id == _main.Id);
        viewModel.EditingName.Should().Be("Main");
        viewModel.EditingName = "Base";
        viewModel.EditingSortOrder = 5;
        viewModel.EditingUseByHours = null;
        await viewModel.SaveCommand.Execute();

        viewModel.Groups.Select(g => g.Name).Should().Equal("Dry", "Wet", "Base");
        Ingredient(viewModel, BreadFlour).GoesIn.Should().Be("Base");
    }

    [Fact]
    public async Task A_group_that_isnt_allowed_is_refused_in_the_rules_words()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.EditingName = "dry";
        await viewModel.SaveCommand.Execute();
        viewModel.ErrorMessage.Should().Be(Failure.DuplicateNameText);

        viewModel.EditingName = "Glaze";
        viewModel.EditingUseByHours = 0;
        await viewModel.SaveCommand.Execute();
        viewModel.ErrorMessage.Should().StartWith("Use-by hours run from 1 to");
        viewModel.Groups.Should().HaveCount(3);
    }

    [Fact]
    public async Task A_group_with_nothing_in_it_is_deleted_once_confirmed_and_one_in_use_is_refused()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.SelectedGroup = viewModel.Groups.Single(g => g.Id == _main.Id);
        await viewModel.DeleteCommand.Execute();
        viewModel.ErrorMessage.Should().Be("Main has 1 ingredient or category in it. Put them in another group first.");

        viewModel.SelectedGroup = viewModel.Groups.Single(g => g.Id == _wet.Id);
        await viewModel.DeleteCommand.Execute();
        viewModel.SuccessMessage.Should().Be("Wet was deleted.");
        viewModel.Groups.Select(g => g.Name).Should().Equal("Main", "Dry");
        viewModel.SelectedGroup.Should().BeNull();
        viewModel.FormTitle.Should().Be("New Group");
    }

    [Fact]
    public async Task Delete_does_nothing_unless_confirmed()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel(confirm: false);
        await viewModel.LoadCommand.Execute();

        viewModel.SelectedGroup = viewModel.Groups.Single(g => g.Id == _wet.Id);
        await viewModel.DeleteCommand.Execute();

        viewModel.Groups.Should().HaveCount(3);
    }

    [Fact]
    public async Task A_categorys_group_puts_its_ingredients_there_and_No_group_takes_it_away()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        var liquids = viewModel.Categories.Single(c => c.Id == LiquidsCategory);
        liquids.GroupId = _wet.Id;
        await viewModel.PickCategoryGroupCommand.Execute(liquids);

        viewModel.SuccessMessage.Should().Be("The ingredients in Liquids go in Wet, unless they have a group of their own.");
        Ingredient(viewModel, Water).Should().Match<IngredientRow>(i => i.GoesIn == "Wet" && i.From == AssignmentScope.Category);

        var flour = viewModel.Categories.Single(c => c.Id == FlourCategory);
        flour.GroupId = GroupOption.NoneId;
        await viewModel.PickCategoryGroupCommand.Execute(flour);

        viewModel.SuccessMessage.Should().Be("Flour has no group now. Its ingredients go in one only if they have their own.");
        Ingredient(viewModel, BreadFlour).IsUnassigned.Should().BeTrue();
        (await Assignments().GetAllAsync(Cancellation)).Should().ContainSingle()
            .Which.Should().Match<GroupAssignment>(a => a.RmsCategoryId == LiquidsCategory && a.GroupId == _wet.Id);
    }

    [Fact]
    public async Task An_ingredients_own_group_beats_its_categorys_until_it_goes_back_to_its_categorys()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        var cakeFlour = Ingredient(viewModel, CakeFlour);
        cakeFlour.OwnGroupId = _dry.Id;
        await viewModel.PickIngredientGroupCommand.Execute(cakeFlour);

        viewModel.SuccessMessage.Should().Be("Cake Flour goes in Dry, whatever its category.");
        Ingredient(viewModel, CakeFlour).Should().Match<IngredientRow>(i => i.GoesIn == "Dry" && i.From == AssignmentScope.Ingredient && i.SavedOwnGroupId == _dry.Id);
        Ingredient(viewModel, BreadFlour).GoesIn.Should().Be("Main");

        cakeFlour = Ingredient(viewModel, CakeFlour);
        cakeFlour.OwnGroupId = GroupOption.NoneId;
        await viewModel.PickIngredientGroupCommand.Execute(cakeFlour);

        viewModel.SuccessMessage.Should().Be("Cake Flour goes where its category puts it: Main.");
        Ingredient(viewModel, CakeFlour).From.Should().Be(AssignmentScope.Category);

        var sugar = Ingredient(viewModel, Sugar);
        sugar.OwnGroupId = _dry.Id;
        await viewModel.PickIngredientGroupCommand.Execute(sugar);
        sugar = Ingredient(viewModel, Sugar);
        sugar.OwnGroupId = GroupOption.NoneId;
        await viewModel.PickIngredientGroupCommand.Execute(sugar);
        viewModel.SuccessMessage.Should().Be("Sugar goes where its category puts it, which is nowhere yet. Give Sugars a group, or Sugar one of its own.");
    }

    [Fact]
    public async Task The_ingredients_can_be_searched_and_narrowed_to_the_unassigned()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.IngredientSearch = "flour";
        viewModel.Ingredients.Select(i => i.Name).Should().Equal("Bread Flour", "Cake Flour");

        viewModel.IngredientSearch = "liq";
        viewModel.Ingredients.Select(i => i.Name).Should().Equal("Water");

        viewModel.IngredientSearch = "";
        viewModel.ShowUnassignedOnly = true;
        viewModel.Ingredients.Select(i => i.Name).Should().Equal("Sugar", "Water");
    }

    [Fact]
    public async Task With_RMS_out_of_reach_the_groups_categories_and_ingredients_still_show_from_the_copy()
    {
        await AddShopAsync();
        _rms.Unavailable = new RmsUnavailableException("Couldn't reach TinapayanRMS at http://localhost:5290.");
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Groups.Should().HaveCount(3);
        viewModel.Categories.Should().HaveCount(3);
        viewModel.Ingredients.Should().HaveCount(4);
    }
}
