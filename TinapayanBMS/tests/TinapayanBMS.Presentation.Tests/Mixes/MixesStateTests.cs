using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Mixes;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Mixes;

/// <summary>
/// The Mixes view against a real database, RMS stood in for: the mixes by role, a mix's batch divided into its groups, a
/// line moved to another group, or some grams of it, and a line put back together, as the WPF app's Mixes screen had them
/// (its MixesViewModelTests, ported), and the record view's own: a move is an edit with its undo, Save writes the whole
/// division, refused over another PC's, and the tabs.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MixesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int FlourCategory = 1, LiquidsCategory = 2, SugarsCategory = 3, SeasoningsCategory = 4, FlavoursCategory = 5;
    private const int BreadFlour = 101, Water = 102, Sugar = 103, Salt = 104, UbeFlavour = 105;
    private const int PandesalDough = 10, BriocheDough = 11, UbeFilling = 20;

    private readonly FakeRmsRecipeSource _rms = new();
    private ComponentGroup _main = null!, _dry = null!, _wet = null!;

    [Test]
    public Task OpenByName_opens_the_mix_a_name_means_best_as_the_Vim_command_line_asks() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();

        view.OpenByName("ube").Should().BeTrue();
        await SettledAsync(view, UbeFilling);
        view.Form!.Lines.Should().HaveCount(2);
        view.OpenByName("dough").Should().BeTrue();
        await SettledAsync(view, BriocheDough);
        view.Form!.HeaderTitle.Should().Be("Brioche Dough", "both doughs hold it, and Brioche comes first by name");
        view.OpenByName("croissant").Should().BeFalse();
        view.Form!.HeaderTitle.Should().Be("Brioche Dough");
    });

    [Test]
    public Task OpenByName_finds_a_mix_the_search_hides_and_clears_the_search() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        view.List.SearchText = "brio";

        view.OpenByName("ube").Should().BeTrue();
        await SettledAsync(view, UbeFilling);

        view.List.SearchText.Should().BeEmpty();
        view.List.VisibleRows.Should().HaveCount(3);
    });

    [Test]
    public Task The_mixes_are_listed_in_a_folder_for_each_role_in_RMSs_order() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();

        view.ErrorMessage.Should().BeNull();
        view.List.Tree.Roots.Select(f => (f.Title, f.Count)).Should().Equal(("Dough", 2), ("Filling", 1));
        view.List.Tree.Roots[0].Children.Select(n => n.Title).Should().Equal("Brioche Dough", "Pandesal Dough");
        view.List.Tree.Find(PandesalDough)!.BatchText.Should().Be("1,740 g");
        view.Groups.Select(g => g.Name).Should().Equal("Main", "Dry", "Wet");
        view.Tabs.All.Should().BeEmpty("the view opens with no mix open");
    });

    [Test]
    public Task The_search_narrows_the_mixes_to_those_whose_name_or_role_holds_it() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();

        view.List.SearchText = "brio";
        view.List.VisibleRows.Select(m => m.Name).Should().Equal("Brioche Dough");
        view.List.Tree.Roots.Select(f => f.Title).Should().Equal("Dough");
        view.List.SearchText = "fill";
        view.List.VisibleRows.Select(m => m.Name).Should().Equal("Ube Filling");
        view.List.SearchText = "";
        view.List.VisibleRows.Should().HaveCount(3);
        view.List.Tree.Roots.Should().HaveCount(2);
    });

    [Test]
    public Task A_mix_nobody_divided_is_all_in_the_first_group() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();

        var form = await OpenAsync(view, PandesalDough);

        form.Caption.Should().Be("Dough · 1,740 g a batch");
        form.Sections.Select(s => s.Title).Should().Equal("Main · 1,740 g");
        form.Lines.Select(l => (l.Ingredient, l.Category, l.Grams, l.SplitText)).Should().Equal(
            ("Bread Flour", "Flour", 1000m, ""),
            ("Water", "Liquids", 600m, ""),
            ("Sugar", "Sugars", 120m, ""),
            ("Salt", "Seasonings", 20m, ""));
        form.Lines.Should().AllSatisfy(l => l.GroupId.Should().Be(_main.Id));
        (form.OverSplitNote, form.HasUnsavedChanges).Should().Be((null, false));
    });

    [Test]
    public Task Picking_a_lines_group_moves_it_there_and_Save_writes_it_for_that_mix_only() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, UbeFilling);

        await form.PickGroupAsync(Line(form, Sugar, _main), _wet);

        form.ErrorMessage.Should().BeNull();
        form.Sections.Select(s => s.Title).Should().Equal("Main · 100 g", "Wet · 300 g");
        form.SelectedLine.Should().Match<MixLineRow>(l => l.IngredientId == Sugar && l.GroupId == _wet.Id);
        form.HasUnsavedChanges.Should().BeTrue();
        (await SavedPartsAsync()).Should().BeEmpty("a move is an edit until Save");

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.SuccessMessage, form.HasUnsavedChanges).Should().Be(("Ube Filling was saved.", false));
        (await SavedPartsAsync()).Should().Equal((UbeFilling, Sugar, _wet.Id, (decimal?)null));
        (await Parts().GetAllAsync(Cancellation)).Single().CachedName.Should().Be("Ube Filling: Sugar");
        // Sugar in the doughs is still in Main.
        Line(await OpenAsync(view, BriocheDough), Sugar, _main).Grams.Should().Be(80m);
    });

    [Test]
    public Task Moving_some_grams_of_a_line_splits_it_between_two_groups() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, PandesalDough);

        form.SelectedLine = Line(form, Sugar, _main);
        form.MoveCaption.Should().Be("Sugar: 120 g a batch in Main");
        form.MoveToGroupId.Should().Be(_dry.Id, "the first group other than its own");
        form.MoveGrams = 30m;
        form.MoveToGroupId = _wet.Id;
        await form.MoveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.Sections.Select(s => s.Title).Should().Equal("Main · 1,710 g", "Wet · 30 g");
        form.Lines.Select(l => (l.Ingredient, l.GroupId, l.Grams, l.SplitText)).Should().Equal(
            ("Bread Flour", _main.Id, 1000m, ""),
            ("Water", _main.Id, 600m, ""),
            ("Sugar", _main.Id, 90m, "Part of 120 g"),
            ("Salt", _main.Id, 20m, ""),
            ("Sugar", _wet.Id, 30m, "Part of 120 g"));
        form.SelectedLine.Should().Match<MixLineRow>(l => l.IngredientId == Sugar && l.GroupId == _main.Id && l.Grams == 90m);

        await form.SaveCommand.ExecuteAsync();
        (await SavedPartsAsync()).Should().BeEquivalentTo([(PandesalDough, Sugar, _main.Id, (decimal?)null), (PandesalDough, Sugar, _wet.Id, (decimal?)30m)]);
    });

    [Test]
    public Task Moving_more_than_the_part_holds_is_refused_and_changes_nothing() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, PandesalDough);

        form.SelectedLine = Line(form, Sugar, _main);
        form.MoveGrams = 150m;
        await form.MoveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be("That group has only 120 g of Sugar to move.");
        (form.HasUnsavedChanges, form.Sections.Count).Should().Be((false, 1));
    });

    [Test]
    public Task Put_Back_Together_puts_a_divided_line_back_whole_in_the_first_group() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await Parts().SetAsync(PandesalDough, Sugar, [new(_dry.Id, null), new(_wet.Id, 30m)], "Pandesal Dough: Sugar", Cancellation);
        var view = await LoadedViewAsync();
        var form = await OpenAsync(view, PandesalDough);
        form.Lines.Should().HaveCount(5);

        form.SelectedLine = Line(form, Water, _main);
        form.PutBackTogetherCommand.CanExecute().Should().BeFalse("Water was never divided");
        form.SelectedLine = Line(form, Sugar, _wet);
        await form.PutBackTogetherCommand.ExecuteAsync();

        form.Sections.Select(s => s.Title).Should().Equal("Main · 1,740 g");
        form.SelectedLine.Should().Match<MixLineRow>(l => l.IngredientId == Sugar && l.Grams == 120m);
        await form.SaveCommand.ExecuteAsync();
        (await SavedPartsAsync()).Should().BeEmpty();
    });

    [Test]
    public Task A_line_split_into_more_than_RMSs_recipe_now_has_is_named() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await Parts().SetAsync(PandesalDough, Sugar, [new(_main.Id, null), new(_dry.Id, 100m), new(_wet.Id, 50m)], "Pandesal Dough: Sugar", Cancellation);
        var view = await LoadedViewAsync();

        var form = await OpenAsync(view, PandesalDough);

        form.OverSplitNote.Should().StartWith("Some ingredients are split into more than the recipe has: Pandesal Dough (Sugar: 150 g of 120 g).");
    });

    [Test]
    public Task A_load_keeps_the_mix_open_and_shows_what_a_sync_brought_under_the_moves_not_yet_saved() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, BriocheDough);
        await form.PickGroupAsync(Line(form, Sugar, _main), _wet);

        AddMix(BriocheDough, "Brioche Dough", "Dough", 1, [(BreadFlour, "Bread Flour", 500m), (Sugar, "Sugar", 90m), (Water, "Water", 250m)]);
        await SyncAsync(_rms);
        await view.LoadCommand.ExecuteAsync();

        view.Form.Should().BeSameAs(form);
        form.Lines.Select(l => (l.Ingredient, l.GroupId, l.Grams)).Should().Equal(
            ("Bread Flour", _main.Id, 500m), ("Water", _main.Id, 250m), ("Sugar", _wet.Id, 90m));
        form.HasUnsavedChanges.Should().BeTrue("the move typed stays");
    });

    [Test]
    public Task With_RMS_out_of_reach_the_mixes_still_show_from_the_copy() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        _rms.Unavailable = new RmsUnavailableException("Could not reach TinapayanRMS at http://localhost:5290.");
        var view = await LoadedViewAsync();

        var form = await OpenAsync(view, PandesalDough);

        (view.ErrorMessage, form.ErrorMessage).Should().Be((null, null));
        view.List.Rows.Should().HaveCount(3);
    });

    [Test]
    public Task Undo_takes_a_move_back_and_Redo_puts_it_back() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, UbeFilling);
        await form.PickGroupAsync(Line(form, Sugar, _main), _wet);

        await form.UndoCommand.ExecuteAsync();
        (form.Sections.Select(s => s.Title).Single(), form.HasUnsavedChanges).Should().Be(("Main · 400 g", false));

        await form.RedoCommand.ExecuteAsync();
        form.Sections.Select(s => s.Title).Should().Equal("Main · 100 g", "Wet · 300 g");
        form.HasUnsavedChanges.Should().BeTrue();
    });

    [Test]
    public Task The_add_ins_products_put_on_the_mix_are_listed_and_one_put_in_a_group_is_saved_whole() => UiThread.RunAsync(async () =>
    {
        var view = await AddInBusinessViewAsync();
        var form = await OpenAsync(view, PandesalDough);

        form.AddIns.Select(a => (a.Ingredient, a.Category, a.UsedBy, a.Group.Name, a.WithLine)).Should().Equal(
            ("Ube Flavour", "Flavours", "Ube Pandesal 30 g, Ube Roll 45 g", "Main", false),
            ("Sugar", "Sugars", "Ube Pandesal 50 g", "Main", true));

        await form.PickAddInGroupAsync(form.AddIns[0], _wet);

        form.ErrorMessage.Should().BeNull();
        form.AddIns[0].Group.Name.Should().Be("Wet");
        form.HasUnsavedChanges.Should().BeTrue();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (await SavedPartsAsync()).Should().Equal((PandesalDough, UbeFlavour, _wet.Id, (decimal?)null));
        Line(await OpenAsync(view, BriocheDough), Sugar, _main).Grams.Should().Be(80m);
        (await OpenAsync(view, BriocheDough)).AddIns.Should().BeEmpty("no product puts anything on top of Brioche Dough");
    });

    [Test]
    public Task An_add_in_of_one_of_the_mixs_own_ingredients_goes_with_its_line_and_Undo_takes_a_pick_back() => UiThread.RunAsync(async () =>
    {
        var view = await AddInBusinessViewAsync();
        var form = await OpenAsync(view, PandesalDough);

        await form.PickGroupAsync(Line(form, Sugar, _main), _dry);
        form.AddIns[1].Group.Name.Should().Be("Dry", "the sugar a product adds goes where the mix's sugar does");
        await form.PickAddInGroupAsync(form.AddIns[1], _wet);
        form.AddIns[1].Group.Name.Should().Be("Dry", "it has no group of its own to pick");

        await form.PickAddInGroupAsync(form.AddIns[0], _dry);
        await form.UndoCommand.ExecuteAsync();
        form.AddIns[0].Group.Name.Should().Be("Main");
        await form.UndoCommand.ExecuteAsync();
        (form.AddIns[1].Group.Name, form.HasUnsavedChanges).Should().Be(("Main", false));
    });

    [Test]
    public Task A_move_and_its_move_back_leave_nothing_to_save() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, UbeFilling);

        await form.PickGroupAsync(Line(form, Sugar, _main), _wet);
        await form.PickGroupAsync(Line(form, Sugar, _wet), _main);

        form.HasUnsavedChanges.Should().BeFalse();
    });

    [Test]
    public Task A_Save_over_another_pcs_save_of_the_mix_is_refused_and_opening_it_again_shows_that() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        view.ConfirmUnsavedChanges.RegisterHandler(context => context.SetOutput(UnsavedChangesAnswer.DontSave));
        await Parts().SetAsync(PandesalDough, Water, [new(_wet.Id, null)], "Pandesal Dough: Water", Cancellation);
        var form = await OpenAsync(view, PandesalDough);
        await form.PickGroupAsync(Line(form, Sugar, _main), _dry);

        await Parts().SetAsync(PandesalDough, Salt, [new(_dry.Id, null)], "Pandesal Dough: Salt", Cancellation);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Pandesal Dough"));
        (Line(form, Sugar, _dry).Grams, form.HasUnsavedChanges).Should().Be((120m, true), "what is typed stays");
        (await SavedPartsAsync()).Should().NotContain(p => p.Ingredient == Sugar);

        (await view.CloseTabAsync(view.Tabs.Active!)).Should().BeTrue();
        form = await OpenAsync(view, PandesalDough);
        Line(form, Salt, _dry).Grams.Should().Be(20m, "opened again, it shows what was saved");
        await form.PickGroupAsync(Line(form, Sugar, _main), _dry);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (await SavedPartsAsync()).Should().BeEquivalentTo(
        [
            (PandesalDough, Water, _wet.Id, (decimal?)null),
            (PandesalDough, Sugar, _dry.Id, (decimal?)null),
            (PandesalDough, Salt, _dry.Id, (decimal?)null),
        ]);
    });

    [Test]
    public Task A_first_Save_of_a_mix_another_pc_divided_since_it_was_opened_is_refused() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, BriocheDough);
        await form.PickGroupAsync(Line(form, Sugar, _main), _wet);

        await Parts().SetAsync(BriocheDough, BreadFlour, [new(_dry.Id, null)], "Brioche Dough: Bread Flour", Cancellation);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Brioche Dough"));
        (await SavedPartsAsync()).Should().Equal((BriocheDough, BreadFlour, _dry.Id, (decimal?)null));
    });

    [Test]
    public Task A_load_shows_another_pcs_save_of_a_mix_open_with_nothing_typed() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var form = await OpenAsync(view, UbeFilling);

        await Parts().SetAsync(UbeFilling, Sugar, [new(_wet.Id, null)], "Ube Filling: Sugar", Cancellation);
        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(form, () => form.Sections.Count == 2);

        form.Sections.Select(s => s.Title).Should().Equal("Main · 100 g", "Wet · 300 g");
        form.HasUnsavedChanges.Should().BeFalse();
    });

    [Test]
    public Task A_pick_opens_in_the_preview_tab_which_the_next_replaces_unless_it_holds_changes() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();

        await OpenAsync(view, PandesalDough);
        var form = await OpenAsync(view, UbeFilling);
        view.Tabs.All.Should().ContainSingle("the next pick replaces the preview tab while it holds nothing unsaved");
        await form.PickGroupAsync(Line(form, Sugar, _main), _wet);
        await OpenAsync(view, BriocheDough);

        view.Tabs.All.Should().HaveCount(2, "a tab with changes stays");
        view.Tabs.Holding(UbeFilling)!.Form.HasUnsavedChanges.Should().BeTrue();
    });

    [Test]
    public Task Closing_a_tab_with_changes_asks_and_Cancel_keeps_it_Dont_Save_closes_it() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessViewAsync();
        var answer = UnsavedChangesAnswer.Cancel;
        view.ConfirmUnsavedChanges.RegisterHandler(context => context.SetOutput(answer));
        var form = await OpenAsync(view, UbeFilling);
        await form.PickGroupAsync(Line(form, Sugar, _main), _wet);
        var tab = view.Tabs.Active!;

        (await view.CloseTabAsync(tab)).Should().BeFalse();
        view.Tabs.All.Should().Contain(tab);

        answer = UnsavedChangesAnswer.DontSave;
        (await view.CloseTabAsync(tab)).Should().BeTrue();
        view.Tabs.All.Should().BeEmpty();
        (await SavedPartsAsync()).Should().BeEmpty("Do not Save saves nothing");
    });

    /// <summary>Main, Dry and Wet, nothing divided yet. Pandesal and Brioche are doughs, Ube Filling a filling.</summary>
    private async Task AddBusinessAsync()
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

    /// <summary>
    /// The business, with Ube Pandesal and Ube Roll putting Ube Flavour on Pandesal Dough at their own grams, Ube Pandesal some
    /// more Sugar too, which the dough has of its own.
    /// </summary>
    private async Task<MixesState> AddInBusinessViewAsync()
    {
        await AddBusinessAsync();
        _rms.Ingredients.Add(new(UbeFlavour, "Ube Flavour", FlavoursCategory, "Flavours", "Purchased"));
        _rms.AddProduct(1, "Ube Pandesal", PandesalDough, 40m, addIns: [new RmsPlanLine(UbeFlavour, "Ube Flavour", 30m), new RmsPlanLine(Sugar, "Sugar", 50m)]);
        _rms.AddProduct(2, "Ube Roll", PandesalDough, 40m, addIns: [new RmsPlanLine(UbeFlavour, "Ube Flavour", 45m)]);
        _rms.AddProduct(3, "Brioche Bun", BriocheDough, 40m);
        await SyncAsync(_rms);
        return await LoadedViewAsync();
    }

    private void AddMix(int id, string name, string role, int roleOrder, IReadOnlyList<(int Id, string Name, decimal Grams)> lines) =>
        _rms.Mixes[id] = new RmsMixDetail(
            new RmsMix(id, name, roleOrder, role, roleOrder, lines.Sum(l => l.Grams), null),
            [.. lines.Select(l => new RmsMixLine(l.Id, l.Name, l.Grams, false))]);

    private MixLinePartRepository Parts() => new(CreateDbContextFactory());

    private async Task<List<(int Mix, int Ingredient, int Group, decimal? Grams)>> SavedPartsAsync() =>
        [.. (await Parts().GetAllAsync(Cancellation)).Select(p => (p.RmsSubAssemblyId, p.RmsIngredientId, p.GroupId, p.Grams))];

    private MixesState CreateView()
    {
        var factory = CreateDbContextFactory();
        return new MixesState(
            new RecipeCopyRepository(factory),
            new ComponentGroupRepository(factory),
            new MixLinePartRepository(factory),
            new InMemoryViewStateStore(),
            new LoggerConfiguration().CreateLogger());
    }

    private async Task<MixesState> LoadedViewAsync()
    {
        var view = CreateView();
        await view.LoadCommand.ExecuteAsync();
        return view;
    }

    private async Task<MixesState> BusinessViewAsync()
    {
        await AddBusinessAsync();
        return await LoadedViewAsync();
    }

    /// <summary>Opens the mix as a click in the list would, and waits for its lines to be read into its form.</summary>
    private static async Task<MixForm> OpenAsync(MixesState view, int mixId)
    {
        view.OpenRecord(mixId);
        await SettledAsync(view, mixId);
        return view.Form!;
    }

    private static Task SettledAsync(MixesState view, int mixId) =>
        Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == mixId, () => $"the form holds mix {view.Form!.EditingId}: {view.Form.ErrorMessage}");

    private static MixLineRow Line(MixForm form, int ingredientId, ComponentGroup group) =>
        form.Lines.Single(l => l.IngredientId == ingredientId && l.GroupId == group.Id);
}
