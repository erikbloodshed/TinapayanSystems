using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Presentation.Tests.Screens;

/// <summary>A record view that shows a new record while nothing is open in it (RecordViewState.StartBlank, docs/adr/0017), and one that doesn't.</summary>
public class RecordViewStateTests
{
    private static readonly ILogger Log = new LoggerConfiguration().CreateLogger();

    private sealed class Note : ScreenState, ITabForm, IDisposable
    {
        public Note()
            : base(Log)
        {
        }

        public int RecordId { get; set => RaiseAndSetIfChanged(ref field, value); }

        public string TabTitle => $"Note {RecordId}";

        public bool HasUnsavedChanges { get; set => RaiseAndSetIfChanged(ref field, value); }

        public int Starts { get; private set; }

        public bool IsDisposed { get; private set; }

        public void StartNew()
        {
            RecordId = 0;
            Starts++;
        }

        public Task<bool> ResolveUnsavedChangesAsync(bool revert) => Task.FromResult(true);

        public void FollowOwnSaveOf(IEnumerable<int> ids)
        {
        }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class Notes : RecordViewState<Note, object>
    {
        private readonly bool _showsBlank;

        public Notes(bool showsBlank = true)
            : base(Log)
        {
            _showsBlank = showsBlank;
            OpenBlank();
        }

        protected override Action<Note>? StartBlank => _showsBlank ? static note => note.StartNew() : null;

        public override ScreenCommand LoadCommand { get; } = ScreenCommand.Of(() => { });

        public override ScreenCommand NewCommand { get; } = ScreenCommand.Of(() => { });

        protected override Note NewForm() => new();

        public override bool OpenByName(string text) => false;

        public override void OpenRecord(int id) => OpenInTab(id, keep: false, note => note.RecordId = id);

        public void OpenKept(int id) => OpenInTab(id, keep: true, note => note.RecordId = id);

        public bool StartNew() => OpenDraft(static note => note.StartNew());

        public Task DeleteAsync(int id)
        {
            ConfirmDelete.RegisterHandler(question => question.SetOutput(true));
            return DeleteRecordAsync(id, null, "Delete?", () => Task.CompletedTask);
        }
    }

    [Test]
    public void It_opens_on_a_new_record_with_nothing_to_close()
    {
        using var notes = new Notes();

        var blank = notes.Tabs.All.Should().ContainSingle().Which;
        (blank.RecordId, blank.IsPreview, blank.Form.Starts).Should().Be((0, true, 1));
        notes.Form.Should().BeSameAs(blank.Form);
        notes.IsBlank(blank).Should().BeTrue();
        notes.CanClose(blank).Should().BeFalse();
    }

    [Test]
    public void One_typed_into_can_be_closed_and_so_can_one_beside_another()
    {
        using var notes = new Notes();
        var blank = notes.Tabs.Active!;

        blank.Form.HasUnsavedChanges = true;
        notes.CanClose(blank).Should().BeTrue();
        blank.Form.HasUnsavedChanges = false;
        notes.CanClose(blank).Should().BeFalse();

        blank.Form.HasUnsavedChanges = true;
        notes.OpenRecord(7);
        blank.Form.HasUnsavedChanges = false;
        notes.Tabs.All.Should().HaveCount(2, "the new one held changes");
        notes.CanClose(blank).Should().BeTrue();
    }

    [Test]
    public async Task The_last_tab_closed_leaves_a_new_record_just_started()
    {
        using var notes = new Notes();
        notes.OpenRecord(7);
        var closed = notes.Tabs.Active!;

        (await notes.CloseTabAsync(closed)).Should().BeTrue();

        closed.Form.IsDisposed.Should().BeTrue();
        var blank = notes.Tabs.All.Should().ContainSingle().Which;
        blank.Should().NotBeSameAs(closed);
        notes.IsBlank(blank).Should().BeTrue();
        (blank.Form.Starts, notes.Tabs.Active).Should().Be((1, blank));
    }

    [Test]
    public async Task The_record_showing_deleted_leaves_a_new_one()
    {
        using var notes = new Notes();
        notes.OpenRecord(7);

        await notes.DeleteAsync(7);

        notes.IsBlank(notes.Tabs.All.Should().ContainSingle().Which).Should().BeTrue();
    }

    [Test]
    public async Task A_tab_closed_with_others_open_leaves_no_new_record()
    {
        using var notes = new Notes();
        notes.OpenKept(7);
        notes.OpenKept(8);

        await notes.CloseTabAsync(notes.Tabs.Active!);

        notes.Tabs.All.Should().ContainSingle().Which.RecordId.Should().Be(7);
    }

    [Test]
    public void A_record_opened_in_a_tab_of_its_own_takes_the_untouched_new_ones_place()
    {
        using var notes = new Notes();
        var blank = notes.Tabs.Active!;

        notes.OpenKept(7);

        notes.Tabs.All.Should().ContainSingle().Which.Should().BeSameAs(blank);
        (blank.RecordId, blank.IsPreview).Should().Be((7, false));

        notes.OpenKept(8);
        notes.Tabs.All.Select(tab => (tab.RecordId, tab.IsPreview)).Should().Equal((7, false), (8, false));
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public void The_untouched_new_one_kept_by_a_double_click_still_gives_its_place(bool keep)
    {
        using var notes = new Notes();
        var blank = notes.Tabs.Active!;
        notes.Keep(blank);

        if (keep)
        {
            notes.OpenKept(7);
        }
        else
        {
            notes.OpenRecord(7);
        }

        notes.Tabs.All.Should().ContainSingle().Which.Should().BeSameAs(blank);
        (blank.RecordId, blank.IsPreview).Should().Be((7, !keep));
    }

    [Test]
    public void With_no_room_for_another_tab_what_shows_stays_and_a_free_one_is_still_used()
    {
        using var notes = new Notes();
        List<int> asked = [];
        notes.HasRoomFor = count =>
        {
            asked.Add(count);
            return count <= 2;
        };

        notes.TabsWithNew.Should().Be(1);
        notes.OpenRecord(7);
        asked.Should().BeEmpty("the untouched one's tab is free");
        notes.OpenKept(8);
        var showing = notes.Form!;
        showing.HasUnsavedChanges = true;

        notes.OpenKept(9);
        notes.Tabs.All.Select(tab => tab.RecordId).Should().Equal(7, 8);
        notes.OpenRecord(9);
        (notes.Tabs.Active!.RecordId, notes.Tabs.All.Count).Should().Be((9, 2), "the preview's is free too");

        notes.Form!.HasUnsavedChanges = true;
        notes.TabsWithNew.Should().Be(3);
        notes.StartNew().Should().BeFalse();
        notes.OpenRecord(10);
        notes.Tabs.All.Select(tab => (tab.RecordId, tab.IsPreview)).Should().Equal((9, true), (8, false));
        notes.OpenRecord(8);
        notes.Form.Should().BeSameAs(showing, "one open already needs no room");
    }

    [Test]
    public async Task A_view_that_starts_none_stays_empty()
    {
        using var notes = new Notes(showsBlank: false);
        notes.Tabs.All.Should().BeEmpty();
        notes.OpenKept(7);
        notes.CanClose(notes.Tabs.Active!).Should().BeTrue();

        await notes.CloseTabAsync(notes.Tabs.Active!);

        notes.Tabs.All.Should().BeEmpty();
        notes.Form.Should().BeNull();
    }
}
