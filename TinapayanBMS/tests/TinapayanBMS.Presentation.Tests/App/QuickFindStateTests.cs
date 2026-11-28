using AwesomeAssertions;
using Serilog;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Shared;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.App;

/// <summary>Find (Ctrl+K): every group and mix by name, best first, opened on its screen. TinapayanRMS's tests, over BMS's records.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class QuickFindStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Every_group_is_found_by_name_and_says_what_it_is() => UiThread.RunAsync(async () =>
    {
        var dry = await AddGroupAsync("Dry Mix", 1);
        await AddGroupAsync("Wet", 2, useByHours: 12);
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.Query = "mix";

        find.Results.Select(r => (r.Screen, r.Id, r.Name, r.Kind, r.Group)).Should().Equal((AppScreen.Groups, dry.Id, "Dry Mix", "Group", "Keeps"));
        find.SelectedResult.Should().Be(find.Results[0], "Enter opens the best match");
        find.Query = "wet";
        find.Results.Single().Group.Should().Be("Use by 12 h");
    });

    [Test]
    public Task Every_mix_from_the_copy_of_RMS_is_found_by_name_with_its_role() => UiThread.RunAsync(async () =>
    {
        var rms = new FakeRmsRecipeSource();
        rms.Mixes[10] = new RmsMixDetail(new RmsMix(10, "Pandesal Dough", 1, "Dough", 1, 1740m, null), []);
        rms.Mixes[20] = new RmsMixDetail(new RmsMix(20, "Ube Filling", 2, "Filling", 2, 400m, null), []);
        await SyncAsync(rms);
        await AddGroupAsync("Dough Extras", 1);
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.Query = "dough";

        find.Results.Select(r => (r.Screen, r.Id, r.Name, r.Kind, r.Group)).Should().Equal(
            (AppScreen.Groups, find.Results[0].Id, "Dough Extras", "Group", "Keeps"),
            (AppScreen.Mixes, 10, "Pandesal Dough", "Mix", "Dough"));
    });

    [Test]
    public void Every_word_is_matched_ignoring_case_and_accents_with_the_closest_names_first()
    {
        QuickFindResult[] records =
        [
            new(AppScreen.Groups, 1, "Cheese Ensaymada", "Group", null),
            new(AppScreen.Groups, 2, "Ensaymada", "Group", null),
            new(AppScreen.Groups, 3, "Ensaymada Ube", "Group", null),
            new(AppScreen.Groups, 4, "Mini-Ensaymada", "Group", null),
            new(AppScreen.Groups, 5, "Pansensaymada", "Group", null),
            new(AppScreen.Groups, 6, "Crème Fraîche", "Group", null),
        ];

        QuickFindState.Match(records, " ensaymada ").Select(r => r.Id).Should().Equal([2, 3, 1, 4, 5], "exact, starts with, a word starts with, then holds it");
        QuickFindState.Match(records, "ube ENSAY").Select(r => r.Id).Should().Equal(3);
        QuickFindState.Match(records, "creme fraiche").Select(r => r.Id).Should().Equal(6);
        QuickFindState.Match(records, "   ").Should().BeEmpty();
    }

    [Test]
    public Task Nothing_typed_or_nothing_found_says_so() => UiThread.RunAsync(async () =>
    {
        await AddGroupAsync("Main", 1);
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.ResultsNote.Should().Be("Type part of a name.");
        find.Query = "zzz";

        find.Results.Should().BeEmpty();
        find.SelectedResult.Should().BeNull();
        find.ResultsNote.Should().Be("No group or mix is named anything like \"zzz\".");
    });

    private QuickFindState Create() =>
        new(new ComponentGroupRepository(CreateDbContextFactory()), new RecipeCopyRepository(CreateDbContextFactory()), new LoggerConfiguration().CreateLogger());
}
