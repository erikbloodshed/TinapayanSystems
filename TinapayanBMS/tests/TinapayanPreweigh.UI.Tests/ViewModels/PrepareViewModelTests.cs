using System.Reactive.Linq;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>
/// The Prepare screen against a real database, RMS stood in for: a worksheet from each of its three sources, and Record
/// Packs saving its packs and asking for their printout.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class PrepareViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int FlourCategory = 1, LiquidsCategory = 2, SugarsCategory = 3, SeasoningsCategory = 4;
    private const int Flour = 101, Water = 102, Sugar = 103, Salt = 104;
    private const int PandesalDough = 10, UbeFilling = 20, Pandesal = 500;

    private static readonly DateTime Now = new(2026, 11, 2, 5, 30, 0);

    private readonly FakeRmsRecipeSource _rms = new();
    private readonly List<PrepSession> _printouts = [];

    private ComponentGroup _main = null!, _dry = null!, _wet = null!;

    /// <summary>
    /// Main, Dry and Wet (12 hours); flour in Main, liquids in Wet and sugars in Dry by their categories; salt in nothing.
    /// Pandesal Dough is flour, water and sugar; Ube Filling is sugar and salt.
    /// </summary>
    private async Task AddShopAsync()
    {
        _main = await AddGroupAsync("Main", 0);
        _dry = await AddGroupAsync("Dry", 1);
        _wet = await AddGroupAsync("Wet", 2, useByHours: 12);

        _rms.Ingredients.AddRange(
        [
            new(Flour, "Flour", FlourCategory, "Flour", "Purchased"),
            new(Water, "Water", LiquidsCategory, "Liquids", "Purchased"),
            new(Sugar, "Sugar", SugarsCategory, "Sugars", "Purchased"),
            new(Salt, "Salt", SeasoningsCategory, "Seasonings", "Purchased"),
        ]);
        _rms.Mixes[PandesalDough] = new RmsMixDetail(
            new RmsMix(PandesalDough, "Pandesal Dough", 1, "Dough", 1, 1720m, null),
            [new(Flour, "Flour", 1000m, true), new(Water, "Water", 600m, false), new(Sugar, "Sugar", 120m, false)]);
        _rms.Mixes[UbeFilling] = new RmsMixDetail(
            new RmsMix(UbeFilling, "Ube Filling", 2, "Filling", 2, 305m, null),
            [new(Sugar, "Sugar", 300m, false), new(Salt, "Salt", 5m, false)]);
        _rms.Products.Add(new RmsProduct(Pandesal, "Pandesal", "Bread", "Production", false, 1));

        var assignments = new GroupAssignmentRepository(CreateDbContextFactory());
        await assignments.SetAsync(AssignmentKey.ForCategory(FlourCategory), _main.Id, "Flour", Cancellation);
        await assignments.SetAsync(AssignmentKey.ForCategory(LiquidsCategory), _wet.Id, "Liquids", Cancellation);
        await assignments.SetAsync(AssignmentKey.ForCategory(SugarsCategory), _dry.Id, "Sugars", Cancellation);
    }

    private PrepareViewModel CreateViewModel(bool confirm = true)
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        var factory = CreateDbContextFactory();
        var viewModel = new PrepareViewModel(
            _rms,
            new ComponentGroupRepository(factory),
            new GroupAssignmentRepository(factory),
            new PackRepository(factory),
            new TestClock(Now),
            new LoggerConfiguration().CreateLogger());
        viewModel.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(confirm));
        viewModel.ShowPrintout.RegisterHandler(interaction =>
        {
            _printouts.Add(interaction.Input);
            interaction.SetOutput(RxVoid.Default);
        });
        return viewModel;
    }

    private static async Task AddAsync(PrepareViewModel viewModel, int mixId, long batches, bool half = false)
    {
        viewModel.MixToAdd = viewModel.Mixes.Single(m => m.Id == mixId);
        viewModel.BatchesToAdd = batches;
        viewModel.AddHalfBatch = half;
        await viewModel.AddMixCommand.Execute();
    }

    private async Task<List<Pack>> SavedPacksAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Packs.Include(p => p.Lines).Include(p => p.PrepSession).OrderBy(p => p.Id).ToListAsync(Cancellation);
    }

    [Fact]
    public async Task The_mixes_products_and_saved_plans_are_read_from_RMS()
    {
        await AddShopAsync();
        _rms.Plans.Add(new RmsSavedPlan(1, "Saturday", Now, new DateOnly(2026, 11, 7), true, [new(Pandesal, 300m, "Pandesal")]));
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Mixes.Select(m => m.Name).Should().Equal("Pandesal Dough", "Ube Filling");
        viewModel.Products.Select(p => p.Name).Should().Equal("Pandesal");
        viewModel.Plans.Single().Should().Match<PlanOption>(p => p.Label.StartsWith("Saturday · ", StringComparison.Ordinal) && p.Details.StartsWith("1 product, half batches allowed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_mix_picked_goes_on_the_worksheet_in_its_groups_its_packs_counted()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await AddAsync(viewModel, PandesalDough, 2, half: true);

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("Pandesal Dough is on the worksheet: 2½ batches.");
        viewModel.Summary.Should().Be("1 mix · 9 packs");
        viewModel.WorksheetTitle.Should().Be("Worksheet: Pandesal Dough × 2½ batches");
        viewModel.Lines.Select(l => (l.Mix.Title, l.Group.Title, l.Ingredient, l.PerBatch, l.Total)).Should().Equal(
            ("Pandesal Dough · 2½ batches", "Main · 1,000 g a batch", "Flour", 1000m, 2500m),
            ("Pandesal Dough · 2½ batches", "Dry · 120 g a batch", "Sugar", 120m, 300m),
            ("Pandesal Dough · 2½ batches", "Wet · 600 g a batch", "Water", 600m, 1500m));
        viewModel.UnassignedNote.Should().BeNull();
    }

    [Fact]
    public async Task Adding_a_mix_already_on_the_worksheet_gives_it_the_new_batches()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await AddAsync(viewModel, PandesalDough, 2);
        await AddAsync(viewModel, PandesalDough, 1);

        viewModel.Summary.Should().Be("1 mix · 3 packs");
    }

    [Fact]
    public async Task Record_Packs_saves_a_numbered_pack_per_group_per_batch_and_asks_for_their_printout()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PandesalDough, 1, half: true);

        await viewModel.RecordCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        var packs = await SavedPacksAsync();
        packs.Select(p => (p.BatchNumber, p.BatchFraction, p.GroupName, p.TotalGrams)).Should().Equal(
            (1, 1m, "Main", 1000m), (1, 1m, "Dry", 120m), (1, 1m, "Wet", 600m), (2, 0.5m, "Main", 500m), (2, 0.5m, "Dry", 60m), (2, 0.5m, "Wet", 300m));
        packs.Should().AllSatisfy(p =>
        {
            p.PreparedAt.Should().Be(Now);
            p.Status.Should().Be(PackStatus.OnHand);
            p.PrepSession!.Source.Should().Be(PrepSource.Mixes);
            p.PrepSession.SourceDescription.Should().Be("Pandesal Dough × 1½ batches");
        });
        packs.Single(p => p is { BatchNumber: 1, GroupName: "Wet" }).UseBy.Should().Be(Now.AddHours(12));
        packs.Single(p => p is { BatchNumber: 1, GroupName: "Main" }).UseBy.Should().BeNull();

        viewModel.SuccessMessage.Should().Be($"Recorded 6 packs, numbered #{packs[0].Id} to #{packs[^1].Id}.");
        _printouts.Should().ContainSingle().Which.Packs.Should().HaveCount(6);
        viewModel.LastRecorded.Should().BeSameAs(_printouts[0]);
        viewModel.Lines.Should().BeEmpty("the worksheet is emptied once it's recorded");
    }

    [Fact]
    public async Task Record_Packs_does_nothing_unless_confirmed()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel(confirm: false);
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PandesalDough, 1);

        await viewModel.RecordCommand.Execute();

        (await SavedPacksAsync()).Should().BeEmpty();
        viewModel.Lines.Should().NotBeEmpty();
        _printouts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_worksheet_with_an_ingredient_in_no_group_names_it_and_isnt_recorded()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, UbeFilling, 1);

        viewModel.UnassignedNote.Should().Be(
            "Some ingredients have no group: Ube Filling (Salt). Give them one on the Groups or Mixes screen before recording.");
        viewModel.Lines.Select(l => l.Group.Title).Should().Equal("Dry · 300 g a batch", "Unassigned");

        await viewModel.RecordCommand.Execute();

        viewModel.ErrorMessage.Should().Be(viewModel.UnassignedNote);
        (await SavedPacksAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_product_is_planned_by_RMS_its_mixes_and_made_ingredients_making_the_worksheet()
    {
        await AddShopAsync();
        _rms.PlanResult = new RmsPlanResult(
            [new RmsPlannedMix(PandesalDough, "Pandesal Dough", "Dough", "Pandesal 300 pcs", 2m, 1720m, [new(Flour, "Flour", 1000m), new(Water, "Water", 600m)])],
            [new RmsPrepared(900, 77, "Sugar Syrup", 400m, [new(Sugar, "Sugar", 250m), new(Water, "Water", 150m)])],
            ["Pandesal has no packaging."]);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        viewModel.SelectedSource = viewModel.Sources.Single(s => s.Source == PrepSource.Product);
        viewModel.ProductToPlan = viewModel.Products.Single();
        viewModel.UnitsToPlan = 300;
        viewModel.HalfBatches = true;

        await viewModel.PlanProductCommand.Execute();

        _rms.PlanRequests.Should().ContainSingle().Which.Should().Match<RmsPlanRequest>(r =>
            r.HalfBatches && r.Orders.Count == 1 && r.Orders[0].ProductId == Pandesal && r.Orders[0].Units == 300m);
        viewModel.WorksheetTitle.Should().Be("Worksheet: Pandesal × 300");
        viewModel.Summary.Should().Be("2 mixes · 6 packs");
        viewModel.Lines.Select(l => l.Mix.Title).Distinct().Should().Equal("Pandesal Dough · 2 batches", "Sugar Syrup · 1 batch");
        viewModel.IssuesNote.Should().Be("TinapayanRMS noted: Pandesal has no packaging.");

        await viewModel.RecordCommand.Execute();
        var packs = await SavedPacksAsync();
        packs.Where(p => p.MixName == "Sugar Syrup").Select(p => (p.RoleName, p.GroupName, p.TotalGrams, p.RmsSubAssemblyId)).Should().Equal(
            (PackRules.MadeIngredientRole, "Dry", 250m, 77), (PackRules.MadeIngredientRole, "Wet", 150m, 77));
        packs[0].PrepSession!.Source.Should().Be(PrepSource.Product);
    }

    [Fact]
    public async Task A_saved_plan_is_planned_as_it_was_saved_and_its_packs_are_for_its_day()
    {
        await AddShopAsync();
        var saturday = new DateOnly(2026, 11, 7);
        _rms.Plans.Add(new RmsSavedPlan(1, "Saturday", Now, saturday, false, [new(Pandesal, 600m, "Pandesal")]));
        _rms.PlanResult = new RmsPlanResult(
            [new RmsPlannedMix(PandesalDough, "Pandesal Dough", "Dough", "Pandesal 600 pcs", 1m, 1720m, [new(Flour, "Flour", 1000m)])], [], []);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        viewModel.SelectedSource = viewModel.Sources.Single(s => s.Source == PrepSource.Plan);
        viewModel.PlanToUse = viewModel.Plans.Single();

        await viewModel.UsePlanCommand.Execute();
        await viewModel.RecordCommand.Execute();

        _rms.PlanRequests.Should().ContainSingle().Which.Should().Match<RmsPlanRequest>(r => !r.HalfBatches && r.Orders[0].Units == 600m);
        var session = (await SavedPacksAsync()).Single().PrepSession!;
        session.Should().Match<PrepSession>(s => s.Source == PrepSource.Plan && s.ForDate == saturday && s.SourceDescription.StartsWith("Saturday · ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Remove_Mix_takes_the_selected_lines_mix_off_the_worksheet()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PandesalDough, 1);
        await AddAsync(viewModel, UbeFilling, 1);

        viewModel.SelectedLine = viewModel.Lines.First(l => l.Ingredient == "Salt");
        await viewModel.RemoveMixCommand.Execute();

        viewModel.SuccessMessage.Should().Be("Ube Filling was taken off the worksheet.");
        viewModel.Lines.Select(l => l.Mix.Title).Distinct().Should().Equal("Pandesal Dough · 1 batch");
        viewModel.UnassignedNote.Should().BeNull();
        viewModel.WorksheetTitle.Should().Be("Worksheet: Pandesal Dough × 1 batch");
    }
}
