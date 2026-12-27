using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Components.Tests.Layout;

/// <summary>The window's tabs over a record view and its page, which moves the address as the records shown change (RecordViewBase).</summary>
public class WorkspaceRecordTests
{
    private static readonly ILogger Log = new LoggerConfiguration().CreateLogger();

    private sealed class Note() : ScreenState(Log), ITabForm, IDisposable
    {
        public int RecordId { get; set => RaiseAndSetIfChanged(ref field, value); }

        public string TabTitle => RecordId == 0 ? "New note" : $"Note {RecordId}";

        public bool HasUnsavedChanges { get; set => RaiseAndSetIfChanged(ref field, value); }

        // Saved, a new one is note 50.
        public Task<bool> ResolveUnsavedChangesAsync(bool revert) => AskAboutUnsavedChangesAsync(
            HasUnsavedChanges,
            TabTitle,
            () =>
            {
                (RecordId, HasUnsavedChanges) = (RecordId == 0 ? 50 : RecordId, false);
                return Task.FromResult(true);
            },
            () =>
            {
                HasUnsavedChanges &= !revert;
                return Task.CompletedTask;
            });

        public void FollowOwnSaveOf(IEnumerable<int> ids)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class Notes : RecordViewState<Note>
    {
        public Notes()
            : base(Log)
        {
            LoadCommand = new ScreenCommand(async () =>
            {
                await Reading;
                OpenRecordWaiting();
            });
            OpenBlank();
        }

        protected override Action<Note> StartBlank => static note => note.RecordId = 0;

        public override ScreenCommand LoadCommand { get; }

        public override ScreenCommand NewCommand => NothingToDo;

        protected override Note NewForm() => new();

        public override bool OpenByName(string text) => false;

        /// <summary>The list being read: until it's done, no record is found.</summary>
        public Task Reading { get; set; } = Task.CompletedTask;

        private readonly HashSet<int> _deleted = [];

        // There's none past 90.
        public override void OpenRecord(int id)
        {
            var isFound = id <= 90 && !_deleted.Contains(id) && Reading.IsCompleted;
            RecordToOpen = isFound ? null : id;
            if (isFound)
            {
                OpenInTab(id, keep: false, note => note.RecordId = id);
            }
        }

        public void Keep(int id) => OpenInTab(id, keep: true, note => note.RecordId = id);

        public Task NewAsync() => AfterUnsavedChangesAsync(() => OpenDraft(static note => note.RecordId = 0));

        /// <summary>Deletes note <paramref name="id"/>, the question answered Yes.</summary>
        public async Task DeleteAsync(int id)
        {
            using var yes = ConfirmDelete.RegisterHandler(question => question.SetOutput(true));
            await DeleteRecordAsync(id, null, "Delete it?", () => Task.FromResult(_deleted.Add(id)));
        }
    }

    private sealed class NotesPage : RecordViewBase<Notes, Note>
    {
        protected override string AddressRoot => "items";

        protected override ScreenCommand LoadCommand => State!.LoadCommand;
    }

    /// <summary>What the app's router does: the page while the address is its view's.</summary>
    private sealed class Router : ComponentBase, IDisposable
    {
        [Inject] private NavigationManager Navigation { get; set; } = null!;

        protected override void OnInitialized() => Navigation.LocationChanged += OnMoved;

        private void OnMoved(object? sender, LocationChangedEventArgs e) => InvokeAsync(StateHasChanged);

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Navigation.ScreenPath().Split('/') is ["items", .. var rest])
            {
                builder.OpenComponent<NotesPage>(0);
                builder.AddComponentParameter(1, nameof(NotesPage.Id), rest is [var id] ? int.Parse(id, null) : (int?)null);
                builder.AddComponentParameter(2, nameof(NotesPage.Number), rest is ["new", var number] ? int.Parse(number, null) : (int?)null);
                builder.CloseComponent();
            }
        }

        public void Dispose() => Navigation.LocationChanged -= OnMoved;
    }

    private sealed class Window : IAsyncDisposable
    {
        private readonly BunitContext _context = AppServices.NewContext();
        private readonly NavigationManager _navigation;
        private readonly IRenderedComponent<Router> _router;

        public Window()
        {
            _context.Services.AddSingleton(Notes);
            _context.Services.GetRequiredService<AppLock>().Unlock();
            _navigation = _context.Services.GetRequiredService<NavigationManager>();
            _navigation.NavigateTo("home");
            _router = _context.Render<Router>();
            Workspace = new(
                _navigation, [new RecordWorkspaceView<Note>("items", Notes)], _context.Services.GetRequiredService<Confirmations>(), new Notices(),
                _context.Services.GetRequiredService<SettingsSections>());
        }

        public Notes Notes { get; } = new();

        public WorkspaceState Workspace { get; }

        /// <summary>
        /// Does <paramref name="work"/>, answering <paramref name="answer"/> if it asks, and waits for the tabs, each by its note or else its
        /// screen, and the address to be as given.
        /// </summary>
        public async Task DoAsync(Func<Task> work, string at, string[] tabs, UnsavedChangesAnswer? answer = null)
        {
            var questions = _context.Services.GetRequiredService<Confirmations>();
            var doing = _router.InvokeAsync(work);
            if (answer is { } given)
            {
                await UntilAsync(() => questions.Question.Should().NotBeNull());
                await _router.InvokeAsync(() => questions.Answer(given));
            }

            await doing;
            await _router.InvokeAsync(() => Notes.Form!.WhenIdleAsync());
            await UntilAsync(() =>
            {
                Workspace.Tabs.Select(tab => (tab.IsShowing ? "*" : null) + (tab.Record?.Name ?? tab.Title)).Should().Equal(tabs);
                _navigation.ScreenPath().Should().Be(at);
            });
        }

        // Not all of it draws anything, which is what bUnit's own wait goes by.
        private async Task UntilAsync(Action assertion)
        {
            for (var tries = 0; tries < 300; tries++)
            {
                try
                {
                    await _router.InvokeAsync(assertion);
                    return;
                }
                catch (AssertionFailedException)
                {
                    await Task.Delay(10);
                }
            }

            await _router.InvokeAsync(assertion);
        }

        public Task DoAsync(Action work, string at, string[] tabs, UnsavedChangesAnswer? answer = null) => DoAsync(
            () =>
            {
                work();
                return Task.CompletedTask;
            },
            at,
            tabs,
            answer);

        public async ValueTask DisposeAsync()
        {
            Workspace.Dispose();
            await _context.DisposeAsync();
        }
    }

    [Test]
    public async Task Records_picked_one_after_another_share_a_tab_and_Back_goes_through_them()
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items"), "items/new/1", ["*New note"]);
        await window.DoAsync(() => notes.OpenRecord(5), "items/5", ["*Note 5"]);
        await window.DoAsync(() => notes.OpenRecord(6), "items/6", ["*Note 6"]);
        await window.DoAsync(() => workspace.OpenAsync("items/7"), "items/7", ["*Note 7"]);

        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/6", ["*Note 6"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/5", ["*Note 5"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "home", ["*Home"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(1), "items/5", ["*Note 5"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(1), "items/6", ["*Note 6"]);
        notes.Tabs.All.Should().ContainSingle();
    }

    [Test]
    public async Task A_tab_has_its_screens_name_whichever_record_it_shows()
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items"), "items/new/1", ["*New note"]);
        await window.DoAsync(workspace.OpenHome, "home", ["New note", "*Home"]);
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["New note", "*Note 5"]);
        workspace.Tabs.Select(tab => (tab.Title, tab.FullTitle)).Should().Equal(("Items", "Items: New note"), ("Items", "Items: Note 5"));

        await window.DoAsync(() => notes.OpenRecord(6), "items/6", ["New note", "*Note 6"]);
        workspace.Tabs.Select(tab => (tab.Title, tab.FullTitle)).Should().Equal(("Items", "Items: New note"), ("Items", "Items: Note 6"));
    }

    [Test]
    public async Task A_new_record_gives_its_place_in_the_history_to_the_next_and_one_not_found_to_the_one_before()
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["*Note 5"]);
        await window.DoAsync(notes.NewAsync, "items/new/1", ["*New note"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/5", ["*Note 5"]);
        workspace.CanGoForward.Should().BeFalse("the new one is no longer there");
        await window.DoAsync(notes.NewAsync, "items/new/1", ["*New note"]);
        await window.DoAsync(() => notes.OpenRecord(6), "items/6", ["*Note 6"]);

        await window.DoAsync(() => workspace.OpenAsync("items/99"), "items/6", ["*Note 6"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/5", ["*Note 5"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "home", ["*Home"]);
    }

    [Test]
    public async Task A_deleted_record_is_nowhere_to_go_back_to()
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["*Note 5"]);
        await window.DoAsync(() => notes.OpenRecord(6), "items/6", ["*Note 6"]);
        await window.DoAsync(() => notes.DeleteAsync(6), "items/new/1", ["*New note"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/5", ["*Note 5"]);
        workspace.CanGoForward.Should().BeFalse();

        // Nor is one that no longer shows, nor what shows already, before it.
        await window.DoAsync(() => notes.OpenRecord(7), "items/7", ["*Note 7"]);
        await window.DoAsync(() => notes.OpenRecord(5), "items/5", ["*Note 5"]);
        await window.DoAsync(() => notes.DeleteAsync(7), "items/5", ["*Note 5"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "home", ["*Home"]);

        // Nor in a tab that showed it once, when it's deleted in another.
        await window.DoAsync(() => workspace.StepHistoryAsync(1), "items/5", ["*Note 5"]);
        await window.DoAsync(() => workspace.OpenAsync("reorder-stock"), "reorder-stock", ["*Reorder Stock"]);
        await window.DoAsync(workspace.OpenHome, "home", ["Reorder Stock", "*Home"]);
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["Reorder Stock", "*Note 5"]);
        await window.DoAsync(() => notes.DeleteAsync(5), "items/new/3", ["Reorder Stock", "*New note"]);
        await window.DoAsync(() => workspace.Show(workspace.Tabs[0]), "reorder-stock", ["*Reorder Stock", "New note"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "home", ["*Home", "New note"]);
    }

    [Test]
    public async Task Two_tabs_at_the_screen_have_a_form_each()
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items"), "items/new/1", ["*New note"]);
        var first = notes.Form!;
        await window.DoAsync(workspace.OpenHome, "home", ["New note", "*Home"]);
        await window.DoAsync(() => workspace.OpenAsync("items"), "items/new/2", ["New note", "*New note"]);
        notes.Form.Should().NotBeSameAs(first);
        notes.Form!.HasUnsavedChanges = true;

        await window.DoAsync(() => workspace.Show(workspace.Tabs[0]), "items/new/1", ["*New note", "New note"]);
        (notes.Form, workspace.Tabs[1].IsDirty).Should().Be((first, true), "switching asks nothing");
        await window.DoAsync(() => notes.OpenRecord(5), "items/5", ["*Note 5", "New note"]);
    }

    [Test]
    public async Task A_record_another_tab_has_is_gone_to_and_one_from_inside_a_screen_opens_beside()
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["*Note 5"]);
        await window.DoAsync(workspace.OpenHome, "home", ["Note 5", "*Home"]);
        await window.DoAsync(() => workspace.OpenAsync("items/6"), "items/6", ["Note 5", "*Note 6"]);
        await window.DoAsync(() => notes.OpenRecord(5), "items/5", ["*Note 5", "Note 6"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "home", ["*Home", "Note 6"]);
        await window.DoAsync(() => workspace.OpenAsync("reorder-stock"), "reorder-stock", ["*Reorder Stock", "Note 6"]);

        await window.DoAsync(() => workspace.OpenBeside("items/8"), "items/8", ["Reorder Stock", "*Note 8", "Note 6"]);
        await window.DoAsync(workspace.CloseShowingAsync, "items/6", ["Reorder Stock", "*Note 6"]);
        await window.DoAsync(workspace.CloseShowingAsync, "reorder-stock", ["*Reorder Stock"]);

        // Those a view opens by itself have a tab each, and the window stays where it is.
        await window.DoAsync(
            () =>
            {
                notes.Keep(1);
                notes.Keep(2);
            },
            "reorder-stock",
            ["*Reorder Stock", "Note 1", "Note 2"]);
        await window.DoAsync(() => workspace.StepAsync(1), "items/1", ["Reorder Stock", "*Note 1", "Note 2"]);
        await window.DoAsync(() => workspace.OpenAsync("home"), "home", ["Reorder Stock", "*Home", "Note 2"]);
        notes.Tabs.All.Where(tab => tab.RecordId > 0).Should().ContainSingle("what showed Note 1 shows Home").Which.RecordId.Should().Be(2);
    }

    [Test]
    public async Task Left_before_its_list_is_read_a_record_opens_in_no_other_tab()
    {
        await using var window = new Window();
        var (notes, workspace, read) = (window.Notes, window.Workspace, new TaskCompletionSource());
        notes.Reading = read.Task;
        await window.DoAsync(() => workspace.OpenAsync("items/7"), "items/7", ["*New note"]);
        await window.DoAsync(() => workspace.OpenAsync("home"), "home", ["*Home"]);

        await window.DoAsync(read.SetResult, "home", ["*Home"]);
        await notes.LoadCommand.ExecuteAsync();
        notes.Tabs.All.Should().OnlyContain(tab => tab.RecordId == 0);
        await window.DoAsync(() => workspace.OpenAsync("items/7"), "items/7", ["*Note 7"]);
    }

    [Test]
    public async Task A_tab_left_for_another_before_its_record_is_read_opens_it_once_its_back()
    {
        await using var window = new Window();
        var (notes, workspace, read) = (window.Notes, window.Workspace, new TaskCompletionSource());
        await window.DoAsync(() => workspace.OpenAsync("items/8"), "items/8", ["*Note 8"]);
        await window.DoAsync(workspace.OpenHome, "home", ["Note 8", "*Home"]);
        notes.Reading = read.Task;
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["Note 8", "*New note"]);
        await window.DoAsync(() => workspace.Show(workspace.Tabs[0]), "items/8", ["*Note 8", "New note"]);

        await window.DoAsync(read.SetResult, "items/8", ["*Note 8", "New note"]);
        await window.DoAsync(() => workspace.Show(workspace.Tabs[1]), "items/5", ["Note 8", "*Note 5"]);
        await window.DoAsync(() => workspace.Show(workspace.Tabs[0]), "items/8", ["*Note 8", "Note 5"]);
        notes.Tabs.All.Should().HaveCount(2);
    }

    [Test]
    public async Task Changes_are_asked_about_before_another_record_and_a_new_one_saved_on_the_way_keeps_its_place()
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["*Note 5"]);
        notes.Form!.HasUnsavedChanges = true;

        await window.DoAsync(() => notes.OpenRecord(6), "items/5", ["*Note 5"], UnsavedChangesAnswer.Cancel);
        await window.DoAsync(() => workspace.OpenAsync("items/6"), "items/5", ["*Note 5"], UnsavedChangesAnswer.Cancel);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/5", ["*Note 5"], UnsavedChangesAnswer.Cancel);
        notes.Form!.HasUnsavedChanges.Should().BeTrue();
        await window.DoAsync(() => notes.OpenRecord(6), "items/6", ["*Note 6"], UnsavedChangesAnswer.DontSave);

        await window.DoAsync(notes.NewAsync, "items/new/1", ["*New note"]);
        notes.Form!.HasUnsavedChanges = true;
        await window.DoAsync(() => workspace.OpenAsync("reorder-stock"), "reorder-stock", ["*Reorder Stock"], UnsavedChangesAnswer.Save);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/50", ["*Note 50"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/6", ["*Note 6"]);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task A_new_record_saved_as_a_pick_or_New_takes_its_form_is_there_to_go_back_to(bool isPick)
    {
        await using var window = new Window();
        var (notes, workspace) = (window.Notes, window.Workspace);
        await window.DoAsync(() => workspace.OpenAsync("items/5"), "items/5", ["*Note 5"]);
        await window.DoAsync(notes.NewAsync, "items/new/1", ["*New note"]);
        notes.Form!.HasUnsavedChanges = true;

        await (isPick
            ? window.DoAsync(() => notes.OpenRecord(6), "items/6", ["*Note 6"], UnsavedChangesAnswer.Save)
            : window.DoAsync(notes.NewAsync, "items/new/1", ["*New note"], UnsavedChangesAnswer.Save));

        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/50", ["*Note 50"]);
        await window.DoAsync(() => workspace.StepHistoryAsync(-1), "items/5", ["*Note 5"]);
    }
}
