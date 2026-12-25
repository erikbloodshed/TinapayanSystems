using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// RecordViewBase gives a record view's tabs an address each: the record in the address opens once the view's load is back,
/// a later address (Back, Forward, a link) opens its record there and then, and the tab showing goes into the address, a
/// new record's by the tab's own number, so Back returns to the one before. A record that's gone is looked for by a load,
/// then leaves the address to the tab showing.
/// </summary>
public class RecordViewBaseTests
{
    private sealed class Thing(ILogger logger) : ScreenState(logger), ITabForm, IDisposable
    {
        public int RecordId
        {
            get;
            set => RaiseAndSetIfChanged(ref field, value);
        }

        public string TabTitle => $"Thing {RecordId}";

        public bool HasUnsavedChanges => false;

        public Task<bool> ResolveUnsavedChangesAsync(bool revert) => Task.FromResult(true);

        public void FollowOwnSaveOf(IEnumerable<int> ids)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class Things : RecordViewState<Thing, object>
    {
        private readonly ILogger _logger;

        public Things(ILogger logger)
            : base(logger)
        {
            _logger = logger;
            Show(AddTab(isPreview: true));
        }

        public List<int> OpenedOnLoad { get; } = [];

        // The page runs no load, so a record it asked for on opening is waited for until another address opens one.
        public override bool IsOpeningRecord => _isWaiting;

        private bool _isWaiting;

        public int Loads { get; private set; }

        public override ScreenCommand LoadCommand => field ??= ScreenCommand.Of(() => Loads++);

        public override ScreenCommand NewCommand { get; } = ScreenCommand.Of(() => { });

        protected override Thing NewForm() => new(_logger);

        public override bool OpenByName(string text) => false;

        public override void OpenRecord(int id)
        {
            _isWaiting = false;
            OpenInTab(id, keep: false, form => form.RecordId = id);
        }

        public override void OpenRecordOnLoad(int id)
        {
            _isWaiting = true;
            OpenedOnLoad.Add(id);
        }

        public void OpenKept(int id) => OpenInTab(id, keep: true, form => form.RecordId = id);
    }

    private sealed class ThingsPage : RecordViewBase<Things, Thing>
    {
        protected override ScreenCommand? LoadCommand => null;

        protected override string AddressRoot => "things";

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "things");
    }

    /// <summary>A view whose list holds what its load last read (<see cref="Stored"/>), as the apps' views do.</summary>
    private sealed class Shelf(ILogger logger) : RecordViewState<Thing, object>(logger)
    {
        private readonly ILogger _logger = logger;
        private List<int> _list = [];

        public List<int> Stored { get; } = [1, 2];

        public bool LoadFails { get; set; }

        /// <summary>What a load waits for once it has read the list; nothing, unless a test holds it up.</summary>
        public Task Merging { get; set; } = Task.CompletedTask;

        /// <summary>A record the load opens itself, as TinapayanBMS's Plan does its kept table.</summary>
        public int? KeptByTheView { get; set; }

        public override ScreenCommand LoadCommand => field ??= new ScreenCommand(async () =>
        {
            List<int> read = [.. Stored];
            await Merging;
            if (LoadFails)
            {
                return;
            }

            _list = read;
            if (KeptByTheView is { } kept)
            {
                OpenInTab(kept, keep: true, form => form.RecordId = kept);
            }

            OpenRecordWaiting();
        });

        public override ScreenCommand NewCommand { get; } = ScreenCommand.Of(() => { });

        protected override Thing NewForm() => new(_logger);

        public override bool OpenByName(string text) => false;

        public override void OpenRecord(int id)
        {
            RecordToOpen = null;
            if (_list.Contains(id))
            {
                Pick(id);
            }
            else
            {
                RecordToOpen = id;
            }
        }

        public void Pick(int id) => OpenInTab(id, keep: false, form => form.RecordId = id);
    }

    private sealed class ShelfPage : RecordViewBase<Shelf, Thing>
    {
        protected override ScreenCommand? LoadCommand => State?.LoadCommand;

        protected override string AddressRoot => "shelf";

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "shelf");
    }

    private static (IRenderedComponent<ShelfPage> Page, Shelf Shelf, NavigationManager Navigation) RenderShelf(BunitContext context, int id, Action<Shelf>? before = null)
    {
        context.Services.AddScoped<Shelf>();
        var shelf = context.Services.GetRequiredService<Shelf>();
        before?.Invoke(shelf);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"shelf/{id}");
        return (context.Render<ShelfPage>(parameters => parameters.Add(p => p.Id, id)), shelf, navigation);
    }

    // The window's Back, Forward or a link: the address first, then the page given what it names.
    private static void GoTo(IRenderedComponent<ShelfPage> page, NavigationManager navigation, int id)
    {
        navigation.NavigateTo($"shelf/{id}");
        page.Render(parameters => parameters.Add(p => p.Id, id));
    }

    private static (IRenderedComponent<ThingsPage> Page, Things Things, NavigationManager Navigation) Render(BunitContext context, int? id)
    {
        context.Services.AddScoped<Things>();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(id is { } at ? $"things/{at}" : "things");
        var page = context.Render<ThingsPage>(parameters => parameters.Add(p => p.Id, id));
        return (page, context.Services.GetRequiredService<Things>(), navigation);
    }

    [Test]
    public async Task The_record_in_the_address_opens_once_the_load_is_back_and_only_once()
    {
        await using var context = AppServices.NewContext();
        var (page, things, _) = Render(context, 13);

        // Given the same address again, as the page is once its load is back: nothing more.
        page.Render(parameters => parameters.Add(p => p.Id, 13));

        things.OpenedOnLoad.Should().Equal(13);
        things.Tabs.All.Should().ContainSingle().Which.Form.RecordId.Should().Be(0, "the load opens it, not the address itself");
    }

    // What Settings changed (a unit, a role, a default) reaches the view and its tabs, which it was open over.
    [Test]
    public async Task Settings_closing_over_the_view_loads_it_again_once()
    {
        await using var context = AppServices.NewContext();
        var (_, things, _) = Render(context, null);
        var settings = context.Services.GetRequiredService<TestSettings>();

        await settings.CloseAsync();

        things.Loads.Should().Be(1);
    }

    [Test]
    public async Task A_view_left_is_not_loaded_when_Settings_closes()
    {
        await using var context = AppServices.NewContext();
        var (page, things, _) = Render(context, null);
        var settings = context.Services.GetRequiredService<TestSettings>();
        await page.InvokeAsync(page.Instance.Dispose);

        await settings.CloseAsync();

        things.Loads.Should().Be(0);
    }

    [Test]
    public async Task A_later_address_opens_its_record_there_and_then_in_the_preview_tab()
    {
        await using var context = AppServices.NewContext();
        var (page, things, _) = Render(context, 13);

        page.Render(parameters => parameters.Add(p => p.Id, 26));

        things.Form!.RecordId.Should().Be(26);
        things.Tabs.All.Should().ContainSingle().Which.IsPreview.Should().BeTrue();
    }

    [Test]
    public async Task The_tab_showing_goes_into_the_address_a_new_records_by_its_number()
    {
        await using var context = AppServices.NewContext();
        var (page, things, navigation) = Render(context, null);
        var blank = things.Tabs.Active!;
        navigation.Uri.Should().EndWith($"/things/new/{blank.Number}", "the view's bare address takes its tab's");

        await page.InvokeAsync(() => things.OpenKept(26));
        await page.WaitForAssertionAsync(() => navigation.Uri.Should().EndWith("/things/26"));

        await page.InvokeAsync(() => things.Show(things.Tabs.All.Single(tab => tab.Form.RecordId == 0)));
        await page.WaitForAssertionAsync(() => navigation.Uri.Should().EndWith($"/things/new/{blank.Number}"));
    }

    // A link, Back or the activity bar has left the view while its tabs still change (a load running, a pick's details read):
    // the window stays where it went, not back on the view.
    [Test]
    public async Task A_tab_changing_once_the_address_is_another_views_leaves_the_address_alone()
    {
        await using var context = AppServices.NewContext();
        var (page, things, navigation) = Render(context, null);

        navigation.NavigateTo("elsewhere/4");
        await page.InvokeAsync(() => things.OpenKept(26));
        await page.InvokeAsync(() => things.Form!.RecordId = 27);

        navigation.Uri.Should().EndWith("/elsewhere/4");
    }

    // It went on being waited for after the load, and the address followed no record picked from then on.
    [Test]
    public async Task A_view_opened_on_a_record_thats_gone_takes_its_own_address_and_follows_the_next_pick()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 99);

        await page.WaitForAssertionAsync(() => navigation.Uri.Should().EndWith("/shelf"));
        shelf.Tabs.All.Should().BeEmpty();

        await page.InvokeAsync(() => shelf.Pick(2));

        await page.WaitForAssertionAsync(() => navigation.Uri.Should().EndWith("/shelf/2"));
    }

    [Test]
    public async Task Back_to_a_record_thats_gone_leaves_the_address_to_the_tab_showing()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);

        GoTo(page, navigation, 99);

        await page.WaitForAssertionAsync(() => navigation.Uri.Should().EndWith("/shelf/1"));
        shelf.IsOpeningRecord.Should().BeFalse();
        shelf.Form!.RecordId.Should().Be(1);
    }

    [Test]
    public async Task A_link_to_a_record_added_since_reads_the_list_again_and_opens_it()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        shelf.Stored.Add(3);

        GoTo(page, navigation, 3);

        await page.WaitForAssertionAsync(() => shelf.Form!.RecordId.Should().Be(3));
        navigation.Uri.Should().EndWith("/shelf/3");
    }

    // The load that failed can't tell whether the record is there: the next one opens it, unless another is picked first.
    [Test]
    public async Task After_a_load_that_failed_the_record_is_still_waited_for_until_another_is_picked()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        shelf.LoadFails = true;
        GoTo(page, navigation, 99);
        shelf.IsOpeningRecord.Should().BeTrue();
        navigation.Uri.Should().EndWith("/shelf/99");

        await page.InvokeAsync(() => shelf.Pick(2));

        await page.WaitForAssertionAsync(() => navigation.Uri.Should().EndWith("/shelf/2"));
    }

    // TinapayanBMS's Plan opens the table this PC kept as it first loads.
    [Test]
    public async Task A_tab_the_load_opens_itself_leaves_the_record_in_the_address_to_open_after_it()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 2, shelf => shelf.KeptByTheView = 1);

        await page.WaitForAssertionAsync(() => shelf.Form!.RecordId.Should().Be(2));
        shelf.Tabs.All.Select(tab => tab.Form.RecordId).Should().Equal(1, 2);
        navigation.Uri.Should().EndWith("/shelf/2");
    }

    [Test]
    public async Task A_new_records_address_drops_the_record_a_failed_load_left_waiting()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        var number = shelf.Tabs.Active!.Number;
        shelf.LoadFails = true;
        shelf.Stored.Add(3);
        GoTo(page, navigation, 3);
        shelf.LoadFails = false;

        navigation.NavigateTo($"shelf/new/{number}");
        page.Render(parameters => parameters.Add(p => p.Id, null).Add(p => p.Number, number));
        await page.InvokeAsync(() => shelf.LoadCommand.ExecuteAsync());

        shelf.Form!.RecordId.Should().Be(1, "record 3 was asked for before it");
        navigation.Uri.Should().EndWith("/shelf/1");
    }

    // The load running when the link is followed read the list before the record was added.
    [Test]
    public async Task A_link_followed_while_an_older_load_runs_opens_the_record_the_newer_one_reads()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        var (older, newer) = (new TaskCompletionSource(), new TaskCompletionSource());
        shelf.Merging = older.Task;
        var loading = page.InvokeAsync(() => shelf.LoadCommand.ExecuteAsync());
        shelf.Stored.Add(3);
        shelf.Merging = newer.Task;
        GoTo(page, navigation, 3);

        older.SetResult();
        await loading;
        navigation.Uri.Should().EndWith("/shelf/3", "the newer load is still to say");
        newer.SetResult();

        await page.WaitForAssertionAsync(() => shelf.Form!.RecordId.Should().Be(3));
        navigation.Uri.Should().EndWith("/shelf/3");
    }

    [Test]
    public async Task With_every_tab_closed_the_address_is_the_views_own()
    {
        await using var context = AppServices.NewContext();
        var (page, things, navigation) = Render(context, null);

        await page.InvokeAsync(() => things.CloseTabAsync(things.Tabs.Active!));

        await page.WaitForAssertionAsync(() => navigation.Uri.Should().EndWith("/things"));
        things.Form.Should().BeNull();
    }
}
