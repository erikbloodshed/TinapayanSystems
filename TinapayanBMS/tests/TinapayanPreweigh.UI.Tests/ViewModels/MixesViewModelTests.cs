using System.Reactive.Linq;
using AwesomeAssertions;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>
/// The Mixes screen against a real database, RMS stood in for: the mixes by role, a mix's batch divided into its groups,
/// a line moved to another group, or some grams of it, and a line put back together.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class MixesViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int FlourCategory = 1, LiquidsCategory = 2, SugarsCategory = 3, SeasoningsCategory = 4;
    private const int BreadFlour = 101, Water = 102, Sugar = 103, Salt = 104;
    private const int PandesalDough = 10, BriocheDough = 11, UbeFilling = 20;

    private readonly FakeRmsRecipeSource _rms = new();

    private ComponentGroup _main = null!, _dry = null!, _wet = null!;

    /// <summary>Main, Dry and Wet, nothing divided yet. Pandesal and Brioche are doughs, Ube Filling a filling.</summary>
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
        await SyncAsync(_rms);
    }

    private void AddMix(int id, string name, string role, int roleOrder, IReadOnlyList<(int Id, string Name, decimal Grams)> lines) =>
        _rms.Mixes[id] = new RmsMixDetail(
            new RmsMix(id, name, roleOrder, role, roleOrder, lines.Sum(l => l.Grams), null),
            [.. lines.Select(l => new RmsMixLine(l.Id, l.Name, l.Grams, false))]);

    private MixLinePartRepository Parts() => new(CreateDbContextFactory());

    private async Task<List<(int Mix, int Ingredient, int Group, decimal? Grams)>> SavedPartsAsync() =>
        [.. (await Parts().GetAllAsync(Cancellation)).Select(p => (p.RmsSubAssemblyId, p.RmsIngredientId, p.GroupId, p.Grams))];

    private MixesViewModel CreateViewModel()
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        var factory = CreateDbContextFactory();
        return new MixesViewModel(new RecipeCopyRepository(factory), new ComponentGroupRepository(factory), new MixLinePartRepository(factory), new LoggerConfiguration().CreateLogger());
    }

    private static async Task PickAsync(MixesViewModel viewModel, int mixId, int lineCount)
    {
        viewModel.SelectedMix = viewModel.Mixes.Single(m => m.Id == mixId);
        await WaitUntilAsync(() => viewModel.Lines.Count == lineCount && viewModel.Title == viewModel.SelectedMix.Name);
    }

    private static MixLineRow Line(MixesViewModel viewModel, int ingredientId, ComponentGroup group) =>
        viewModel.Lines.Single(l => l.IngredientId == ingredientId && l.SavedGroupId == group.Id);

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
    public async Task OpenByName_finds_a_mix_the_search_hides_and_clears_the_search()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        viewModel.MixSearch = "brio";

        viewModel.OpenByName("ube").Should().BeTrue();

        viewModel.MixSearch.Should().BeEmpty();
        viewModel.SelectedMix!.Name.Should().Be("Ube Filling");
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
    public async Task The_search_narrows_the_mixes_to_those_whose_name_or_role_holds_it()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.MixSearch = "brio";
        viewModel.Mixes.Select(m => m.Name).Should().Equal("Brioche Dough");

        viewModel.MixSearch = "fill";
        viewModel.Mixes.Select(m => m.Name).Should().Equal("Ube Filling");

        viewModel.MixSearch = "";
        viewModel.Mixes.Should().HaveCount(3);
    }

    [Fact]
    public async Task A_mix_nobody_divided_is_all_in_the_first_group()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await PickAsync(viewModel, PandesalDough, 4);

        viewModel.Caption.Should().Be("Dough · 1,740 g a batch");
        viewModel.Lines.Select(l => (l.Ingredient, l.Section.Title, l.Grams, l.SplitText)).Should().Equal(
            ("Bread Flour", "Main · 1,740 g", 1000m, ""),
            ("Water", "Main · 1,740 g", 600m, ""),
            ("Sugar", "Main · 1,740 g", 120m, ""),
            ("Salt", "Main · 1,740 g", 20m, ""));
        viewModel.Lines.Should().AllSatisfy(l => l.GroupId.Should().Be(_main.Id));
        viewModel.OverSplitNote.Should().BeNull();
    }

    [Fact]
    public async Task Picking_a_lines_group_moves_it_there_in_that_mix_only()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, UbeFilling, 2);

        var sugar = Line(viewModel, Sugar, _main);
        sugar.GroupId = _wet.Id;
        await viewModel.PickGroupCommand.Execute(sugar);

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("300 g of Sugar a batch goes in Wet in Ube Filling now.");
        viewModel.Lines.Select(l => (l.Ingredient, l.Section.Title)).Should().Equal(("Water", "Main · 100 g"), ("Sugar", "Wet · 300 g"));
        viewModel.SelectedLine.Should().Match<MixLineRow>(l => l.IngredientId == Sugar && l.SavedGroupId == _wet.Id);
        (await SavedPartsAsync()).Should().Equal((UbeFilling, Sugar, _wet.Id, (decimal?)null));
        (await Parts().GetAllAsync(Cancellation)).Single().CachedName.Should().Be("Ube Filling: Sugar");

        // Sugar in the doughs is still in Main.
        await PickAsync(viewModel, BriocheDough, 2);
        Line(viewModel, Sugar, _main).Grams.Should().Be(80m);
    }

    [Fact]
    public async Task Moving_some_grams_of_a_line_splits_it_between_two_groups()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, PandesalDough, 4);

        viewModel.SelectedLine = Line(viewModel, Sugar, _main);
        viewModel.MoveCaption.Should().Be("Sugar: 120 g a batch in Main");
        viewModel.MoveToGroupId.Should().Be(_dry.Id, "the first group other than its own");
        viewModel.MoveGrams = 30m;
        viewModel.MoveToGroupId = _wet.Id;
        await viewModel.MoveCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("30 g of Sugar a batch goes in Wet in Pandesal Dough now.");
        viewModel.Lines.Select(l => (l.Ingredient, l.Section.Title, l.Grams, l.SplitText)).Should().Equal(
            ("Bread Flour", "Main · 1,710 g", 1000m, ""),
            ("Water", "Main · 1,710 g", 600m, ""),
            ("Sugar", "Main · 1,710 g", 90m, "Part of 120 g"),
            ("Salt", "Main · 1,710 g", 20m, ""),
            ("Sugar", "Wet · 30 g", 30m, "Part of 120 g"));
        viewModel.SelectedLine.Should().Match<MixLineRow>(l => l.IngredientId == Sugar && l.SavedGroupId == _main.Id && l.Grams == 90m);
        (await SavedPartsAsync()).Should().BeEquivalentTo([(PandesalDough, Sugar, _main.Id, (decimal?)null), (PandesalDough, Sugar, _wet.Id, (decimal?)30m)]);
    }

    [Fact]
    public async Task Moving_more_than_the_part_holds_is_refused_and_nothing_is_saved()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, PandesalDough, 4);

        viewModel.SelectedLine = Line(viewModel, Sugar, _main);
        viewModel.MoveGrams = 150m;
        await viewModel.MoveCommand.Execute();

        viewModel.ErrorMessage.Should().Be("That group has only 120 g of Sugar to move.");
        (await SavedPartsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Put_Back_Together_puts_a_divided_line_back_whole_in_the_first_group()
    {
        await AddShopAsync();
        await Parts().SetAsync(PandesalDough, Sugar, [new(_dry.Id, null), new(_wet.Id, 30m)], "Pandesal Dough: Sugar", Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await PickAsync(viewModel, PandesalDough, 5);

        viewModel.SelectedLine = Line(viewModel, Water, _main);
        (await viewModel.PutBackTogetherCommand.CanExecute.FirstAsync()).Should().BeFalse("Water was never divided");
        viewModel.SelectedLine = Line(viewModel, Sugar, _wet);
        await viewModel.PutBackTogetherCommand.Execute();

        viewModel.SuccessMessage.Should().Be("All of Sugar goes in Main in Pandesal Dough again.");
        viewModel.Lines.Select(l => l.Section.Title).Distinct().Should().Equal("Main · 1,740 g");
        viewModel.SelectedLine.Should().Match<MixLineRow>(l => l.IngredientId == Sugar && l.Grams == 120m);
        (await SavedPartsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_line_split_into_more_than_RMSs_recipe_now_has_is_named()
    {
        await AddShopAsync();
        await Parts().SetAsync(PandesalDough, Sugar, [new(_main.Id, null), new(_dry.Id, 100m), new(_wet.Id, 50m)], "Pandesal Dough: Sugar", Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await PickAsync(viewModel, PandesalDough, 5);

        viewModel.OverSplitNote.Should().StartWith("Some ingredients are split into more than the recipe has: Pandesal Dough (Sugar: 150 g of 120 g).");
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
