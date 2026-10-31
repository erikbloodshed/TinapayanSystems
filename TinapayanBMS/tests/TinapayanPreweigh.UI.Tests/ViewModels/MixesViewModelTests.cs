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
/// The Mixes screen against a real database, RMS stood in for: the mixes by role, a mix's lines in their groups, and a
/// line's group picked for that mix only.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class MixesViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int FlourCategory = 1, LiquidsCategory = 2, SugarsCategory = 3, SeasoningsCategory = 4;
    private const int BreadFlour = 101, Water = 102, Sugar = 103, Salt = 104;
    private const int PandesalDough = 10, BriocheDough = 11, UbeFilling = 20;

    private readonly FakeRmsRecipeSource _rms = new();

    private ComponentGroup _main = null!, _dry = null!, _wet = null!;

    /// <summary>
    /// Main, Dry and Wet; flour goes in Main and liquids in Wet by their categories, sugar in Dry by the ingredient, and salt
    /// in nothing. Pandesal and Brioche are doughs, Ube Filling a filling.
    /// </summary>
    private async Task AddShopAsync()
    {
        _main = await AddGroupAsync("Main", 0);
        _dry = await AddGroupAsync("Dry", 1);
        _wet = await AddGroupAsync("Wet", 2, useByHours: 12);

        _rms.Ingredients.AddRange(
        [
            new(BreadFlour, "Bread Flour", FlourCategory, "Flour", "Purchased"),
            new(Water, "Water", LiquidsCategory, "Liquids", "Purchased"),
            new(Sugar, "Sugar", SugarsCategory, "Sugars", "Purchased"),
            new(Salt, "Salt", SeasoningsCategory, "Seasonings", "Purchased"),
        ]);
        AddMix(PandesalDough, "Pandesal Dough", "Dough", 1, [(BreadFlour, "Bread Flour", 1000m), (Water, "Water", 600m), (Sugar, "Sugar", 120m), (Salt, "Salt", 20m)]);
        AddMix(BriocheDough, "Brioche Dough", "Dough", 1, [(BreadFlour, "Bread Flour", 500m), (Sugar, "Sugar", 80m)]);
        AddMix(UbeFilling, "Ube Filling", "Filling", 2, [(Sugar, "Sugar", 300m), (Water, "Water", 100m)]);

        var assignments = Assignments();
        await assignments.SetAsync(AssignmentKey.ForCategory(FlourCategory), _main.Id, "Flour", Cancellation);
        await assignments.SetAsync(AssignmentKey.ForCategory(LiquidsCategory), _wet.Id, "Liquids", Cancellation);
        await assignments.SetAsync(AssignmentKey.ForIngredient(Sugar), _dry.Id, "Sugar", Cancellation);
        await SyncAsync(_rms);
    }

    private void AddMix(int id, string name, string role, int roleOrder, IReadOnlyList<(int Id, string Name, decimal Grams)> lines) =>
        _rms.Mixes[id] = new RmsMixDetail(
            new RmsMix(id, name, roleOrder, role, roleOrder, lines.Sum(l => l.Grams), null),
            [.. lines.Select(l => new RmsMixLine(l.Id, l.Name, l.Grams, false))]);

    private GroupAssignmentRepository Assignments() => new(CreateDbContextFactory());

    private MixesViewModel CreateViewModel()
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        var factory = CreateDbContextFactory();
        return new MixesViewModel(new RecipeCopyRepository(factory), new ComponentGroupRepository(factory), new GroupAssignmentRepository(factory), new LoggerConfiguration().CreateLogger());
    }

    private static async Task PickAsync(MixesViewModel viewModel, int mixId, int lineCount)
    {
        viewModel.SelectedMix = viewModel.Mixes.Single(m => m.Id == mixId);
        await WaitUntilAsync(() => viewModel.Lines.Count == lineCount && viewModel.Title == viewModel.SelectedMix.Name);
    }

    private static MixLineRow Line(MixesViewModel viewModel, int ingredientId) => viewModel.Lines.Single(l => l.IngredientId == ingredientId);

    [Fact]
    public async Task OpenByName_picks_the_mix_a_name_means_best_as_the_Vim_command_line_asks()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.OpenByName("ube").Should().BeTrue();
        await WaitUntilAsync(() => viewModel.Lines.Count == 2 && viewModel.Title == "Ube Filling");

        viewModel.OpenByName("dough").Should().BeTrue();
        viewModel.SelectedMix!.Name.Should().Be("Brioche Dough", "both doughs hold it, and Brioche comes first by name");
        viewModel.OpenByName("croissant").Should().BeFalse();
        viewModel.SelectedMix!.Name.Should().Be("Brioche Dough");
    }

    [Fact]
    public async Task The_mixes_are_listed_under_their_roles_in_RMSs_order()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Mixes.Select(m => (m.Name, m.Role.Title)).Should().BeEquivalentTo(
            [("Brioche Dough", "Dough"), ("Pandesal Dough", "Dough"), ("Ube Filling", "Filling")]);
        viewModel.Mixes.Select(m => m.Role).Distinct().Order().Select(r => r.Title).Should().Equal("Dough", "Filling");
        viewModel.Groups.Select(g => g.Name).Should().Equal("Main", "Dry", "Wet");
    }

    [Fact]
    public async Task A_mixs_lines_are_split_into_their_groups_in_order_with_the_unassigned_last_and_named()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await PickAsync(viewModel, PandesalDough, 4);

        viewModel.Caption.Should().Be("Dough · 1,740 g a batch");
        viewModel.Lines.Select(l => (l.Ingredient, l.Section.Title, l.FromText)).Should().Equal(
            ("Bread Flour", "Main · 1,000 g", "Its category"),
            ("Sugar", "Dry · 120 g", "The ingredient"),
            ("Water", "Wet · 600 g", "Its category"),
            ("Salt", "Unassigned", "Nothing yet"));
        viewModel.Lines.Select(l => l.Section).Should().BeInAscendingOrder();
        Line(viewModel, Salt).GroupId.Should().BeNull();
        viewModel.UnassignedNote.Should().Be("1 ingredient has no group: Salt. Pick one for each before this mix is weighed.");
    }

    [Fact]
    public async Task Picking_a_lines_group_puts_it_there_in_that_mix_only()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, UbeFilling, 2);

        var sugar = Line(viewModel, Sugar);
        sugar.GroupId = _wet.Id;
        await viewModel.PickGroupCommand.Execute(sugar);

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("Sugar goes in Wet in Ube Filling only.");
        Line(viewModel, Sugar).Should().Match<MixLineRow>(l => l.SavedGroupId == _wet.Id && l.From == AssignmentScope.MixLine);
        viewModel.Lines.Select(l => l.Section.Title).Should().Equal("Wet · 400 g", "Wet · 400 g");
        (await Assignments().GetAllAsync(Cancellation)).Should().ContainSingle(a => a.Scope == AssignmentScope.MixLine)
            .Which.Should().Match<GroupAssignment>(a => a.RmsSubAssemblyId == UbeFilling && a.RmsIngredientId == Sugar && a.CachedName == "Ube Filling: Sugar");

        // Sugar in the doughs is still Dry.
        await PickAsync(viewModel, BriocheDough, 2);
        Line(viewModel, Sugar).SavedGroupId.Should().Be(_dry.Id);
    }

    [Fact]
    public async Task Picking_the_group_the_ingredient_gives_takes_the_lines_own_away()
    {
        await AddShopAsync();
        await Assignments().SetAsync(AssignmentKey.ForMixLine(UbeFilling, Sugar), _wet.Id, "Ube Filling: Sugar", Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, UbeFilling, 2);

        var sugar = Line(viewModel, Sugar);
        sugar.GroupId = _dry.Id;
        await viewModel.PickGroupCommand.Execute(sugar);

        viewModel.SuccessMessage.Should().Be("Sugar goes in Dry in Ube Filling, as it does everywhere.");
        Line(viewModel, Sugar).From.Should().Be(AssignmentScope.Ingredient);
        (await Assignments().GetAllAsync(Cancellation)).Should().NotContain(a => a.Scope == AssignmentScope.MixLine);
    }

    [Fact]
    public async Task Use_Ingredients_Group_takes_a_lines_own_group_away()
    {
        await AddShopAsync();
        await Assignments().SetAsync(AssignmentKey.ForMixLine(UbeFilling, Sugar), _wet.Id, "Ube Filling: Sugar", Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, UbeFilling, 2);

        viewModel.SelectedLine = Line(viewModel, Water);
        (await viewModel.UseIngredientGroupCommand.CanExecute.FirstAsync()).Should().BeFalse("Water's group comes from its category");
        viewModel.SelectedLine = Line(viewModel, Sugar);
        await viewModel.UseIngredientGroupCommand.Execute();

        viewModel.SuccessMessage.Should().Be("Sugar goes in Dry in Ube Filling, as it does everywhere.");
        viewModel.SelectedLine.Should().Match<MixLineRow>(l => l.IngredientId == Sugar && l.SavedGroupId == _dry.Id && l.From == AssignmentScope.Ingredient);
        (await Assignments().GetAllAsync(Cancellation)).Should().NotContain(a => a.Scope == AssignmentScope.MixLine);
    }

    [Fact]
    public async Task Giving_the_unassigned_line_a_group_clears_the_note()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, PandesalDough, 4);

        var salt = Line(viewModel, Salt);
        salt.GroupId = _dry.Id;
        await viewModel.PickGroupCommand.Execute(salt);

        viewModel.UnassignedNote.Should().BeNull();
        viewModel.Lines.Select(l => l.Section.Title).Distinct().Should().Equal("Main · 1,000 g", "Dry · 140 g", "Wet · 600 g");
    }

    [Fact]
    public async Task A_refresh_keeps_the_picked_mix_and_shows_what_a_sync_brought()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, BriocheDough, 2);

        AddMix(BriocheDough, "Brioche Dough", "Dough", 1, [(BreadFlour, "Bread Flour", 500m), (Sugar, "Sugar", 80m), (Water, "Water", 250m)]);
        await SyncAsync(_rms);
        await viewModel.LoadCommand.Execute();

        viewModel.SelectedMix!.Id.Should().Be(BriocheDough);
        viewModel.Lines.Select(l => l.Ingredient).Should().Equal("Bread Flour", "Sugar", "Water");
    }

    [Fact]
    public async Task With_RMS_out_of_reach_the_mixes_still_show_from_the_copy()
    {
        await AddShopAsync();
        _rms.Unavailable = new RmsUnavailableException("Couldn't reach TinapayanRMS at http://localhost:5290.");
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, PandesalDough, 4);

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Mixes.Should().HaveCount(3);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        condition().Should().BeTrue("the screen should have settled");
    }
}
