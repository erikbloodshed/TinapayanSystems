using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Groups;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Groups;

/// <summary>
/// The Groups view, a record view as TinapayanRMS's are: the groups listed in their order, a form in a tab of its own for
/// each, New, Save, Delete and the Vim keys' <c>:e</c> as the WPF app's Groups screen had them (its GroupsViewModelTests,
/// ported), and the record view's own: the preview tab, undo, renaming in place, and a Save refused over another PC's.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class GroupsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task The_groups_are_listed_in_their_order_with_how_long_their_packs_keep() => UiThread.RunAsync(async () =>
    {
        await AddGroupAsync("Wet", 3, useByHours: 12);
        await AddGroupAsync("Main", 1);
        await AddGroupAsync("Dry", 2);

        var view = await LoadedViewAsync();

        view.ErrorMessage.Should().BeNull();
        view.List.Nodes.Select(n => (n.Title, n.UseByText)).Should().Equal(("Main", "Keeps"), ("Dry", "Keeps"), ("Wet", "12 h"));
    });

    [Test]
    public Task The_view_opens_on_a_new_group_next_in_order_and_saving_it_picks_it() => UiThread.RunAsync(async () =>
    {
        await AddGroupAsync("Main", 1);
        await AddGroupAsync("Dry", 2);
        var view = await LoadedViewAsync();
        var form = view.Form!;

        (form.RecordId, form.TabTitle, form.EditingOrder).Should().Be((0, "New group", 3), "the form opens on a new group, next after the groups loaded");
        form.HasUnsavedChanges.Should().BeFalse("the order a load gives a blank group is nothing to save");

        form.EditingName = "Filling";
        form.EditingUseByHours = 24;
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("Filling was saved.");
        view.List.Rows.Select(g => g.Name).Should().Equal("Main", "Dry", "Filling");
        form.SelectedRow.Should().Match<ComponentGroup>(g => g.Name == "Filling" && g.UseByHours == 24 && g.SortOrder == 3);
        (form.TabTitle, form.HasUnsavedChanges).Should().Be(("Filling", false));
    });

    [Test]
    public Task Editing_a_group_saves_its_name_order_and_use_by() => UiThread.RunAsync(async () =>
    {
        var main = await AddGroupAsync("Main", 1);
        await AddGroupAsync("Dry", 2);
        await AddGroupAsync("Wet", 3);
        var view = await LoadedViewAsync();

        view.OpenRecord(main.Id);
        var form = view.Form!;
        form.EditingName.Should().Be("Main");
        form.EditingName = "Base";
        form.EditingOrder = 9;
        form.EditingUseByHours = 6;
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        view.List.Rows.Select(g => (g.Name, g.SortOrder, g.UseByHours)).Should().Equal(("Dry", 2, null), ("Wet", 3, null), ("Base", 9, (int?)6));
    });

    [Test]
    public Task A_group_that_isnt_allowed_is_refused_in_the_rules_words_and_what_is_typed_stays() => UiThread.RunAsync(async () =>
    {
        await AddGroupAsync("Main", 1);
        await AddGroupAsync("Dry", 2);
        var view = await LoadedViewAsync();
        var form = view.Form!;

        form.EditingName = "main";
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().Be(Failure.DuplicateNameText);

        form.EditingName = "Glaze";
        form.EditingUseByHours = 0;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().StartWith("Use-by hours run from 1 to");

        view.List.Rows.Should().HaveCount(2);
        (form.EditingName, form.HasUnsavedChanges).Should().Be(("Glaze", true));
    });

    [Test]
    public Task A_group_no_mix_weighs_into_is_deleted_once_confirmed_and_one_in_use_is_refused() => UiThread.RunAsync(async () =>
    {
        var main = await AddGroupAsync("Main", 1);
        await AddGroupAsync("Dry", 2);
        var wet = await AddGroupAsync("Wet", 3);
        await AddPartAsync(main.Id);
        var view = await LoadedViewAsync();
        view.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));

        view.OpenRecord(main.Id);
        await view.Form!.DeleteCommand.ExecuteAsync();
        view.Form!.ErrorMessage.Should().Be("1 mix weighs part of a batch into Main. Move those parts to another group on the Mixes screen first.");

        view.OpenRecord(wet.Id);
        await view.Form!.DeleteCommand.ExecuteAsync();

        view.List.Rows.Select(g => g.Name).Should().Equal("Main", "Dry");
        view.Tabs.Holding(wet.Id).Should().BeNull("its tab closed with it");
    });

    [Test]
    public Task Delete_does_nothing_unless_confirmed() => UiThread.RunAsync(async () =>
    {
        var wet = await AddGroupAsync("Wet", 1);
        var view = await LoadedViewAsync();
        view.ConfirmDelete.RegisterHandler(context => context.SetOutput(false));

        view.OpenRecord(wet.Id);
        await view.Form!.DeleteCommand.ExecuteAsync();

        view.List.Rows.Should().ContainSingle();
        view.Tabs.Holding(wet.Id).Should().NotBeNull();
    });

    [Test]
    public Task OpenByName_opens_the_group_a_name_means_best_as_the_Vim_command_line_asks() => UiThread.RunAsync(async () =>
    {
        await AddGroupAsync("Main", 1);
        await AddGroupAsync("Wet", 2);
        var view = await LoadedViewAsync();

        view.OpenByName("we").Should().BeTrue();
        view.Form!.SelectedRow!.Name.Should().Be("Wet");
        view.OpenByName("filling").Should().BeFalse();
        view.Form!.SelectedRow!.Name.Should().Be("Wet");
    });

    [Test]
    public Task A_pick_opens_in_the_preview_tab_which_the_next_replaces_unless_it_holds_changes() => UiThread.RunAsync(async () =>
    {
        var main = await AddGroupAsync("Main", 1);
        var dry = await AddGroupAsync("Dry", 2);
        var view = await LoadedViewAsync();

        view.OpenRecord(main.Id);
        view.Tabs.All.Should().ContainSingle().Which.IsPreview.Should().BeTrue();
        view.OpenRecord(dry.Id);
        view.Tabs.All.Should().ContainSingle("the next pick replaces the preview tab while it holds nothing unsaved");

        view.Form!.EditingUseByHours = 6;
        view.OpenRecord(main.Id);

        view.Tabs.All.Should().HaveCount(2, "a tab with changes stays");
        view.Tabs.Holding(dry.Id)!.Form.HasUnsavedChanges.Should().BeTrue();
        view.Form!.SelectedRow!.Name.Should().Be("Main");
    });

    [Test]
    public Task Undo_takes_a_change_back_and_Redo_puts_it_back() => UiThread.RunAsync(async () =>
    {
        var main = await AddGroupAsync("Main", 1);
        var view = await LoadedViewAsync();
        view.OpenRecord(main.Id);
        var form = view.Form!;

        ((IUndoRecorder)form).AsUndoStep(() => form.EditingName = "Base");
        form.HasUnsavedChanges.Should().BeTrue();

        await form.UndoCommand.ExecuteAsync();
        (form.EditingName, form.HasUnsavedChanges).Should().Be(("Main", false));

        await form.RedoCommand.ExecuteAsync();
        form.EditingName.Should().Be("Base");
    });

    [Test]
    public Task Closing_a_tab_with_changes_asks_and_Cancel_keeps_it_Dont_Save_closes_it() => UiThread.RunAsync(async () =>
    {
        var main = await AddGroupAsync("Main", 1);
        var view = await LoadedViewAsync();
        var answer = UnsavedChangesAnswer.Cancel;
        view.ConfirmUnsavedChanges.RegisterHandler(context => context.SetOutput(answer));
        view.OpenRecord(main.Id);
        view.Form!.EditingUseByHours = 6;
        var tab = view.Tabs.Active!;

        (await view.CloseTabAsync(tab)).Should().BeFalse();
        view.Tabs.All.Should().Contain(tab);

        answer = UnsavedChangesAnswer.DontSave;
        (await view.CloseTabAsync(tab)).Should().BeTrue();
        view.Tabs.All.Should().BeEmpty();
        (await StoredAsync(main.Id)).UseByHours.Should().BeNull("Do not Save saves nothing");
    });

    [Test]
    public Task A_save_over_another_pcs_save_is_refused_and_opening_the_group_again_shows_it() => UiThread.RunAsync(async () =>
    {
        var dry = await AddGroupAsync("Dry", 2);
        var view = await LoadedViewAsync();
        view.ConfirmUnsavedChanges.RegisterHandler(context => context.SetOutput(UnsavedChangesAnswer.DontSave));
        view.OpenRecord(dry.Id);
        var form = view.Form!;
        form.EditingUseByHours = 12;

        await AnotherPcRenamesAsync(dry.Id, "Dry Mix");
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Dry Mix"));
        (form.EditingUseByHours, form.HasUnsavedChanges).Should().Be((12, true), "what is typed stays");
        (await StoredAsync(dry.Id)).Should().Match<ComponentGroup>(g => g.Name == "Dry Mix" && g.UseByHours == null);

        (await view.CloseTabAsync(view.Tabs.Active!)).Should().BeTrue();
        view.OpenRecord(dry.Id);
        view.Form!.EditingName.Should().Be("Dry Mix", "opened again, it shows what was saved");
        view.Form!.EditingUseByHours = 12;
        await view.Form!.SaveCommand.ExecuteAsync();

        view.Form!.ErrorMessage.Should().BeNull();
        (await StoredAsync(dry.Id)).UseByHours.Should().Be(12);
    });

    [Test]
    public Task A_group_renamed_in_the_list_is_saved_at_once_and_its_form_takes_the_name() => UiThread.RunAsync(async () =>
    {
        var wet = await AddGroupAsync("Wet", 1);
        var view = await LoadedViewAsync();
        view.OpenRecord(wet.Id);
        var node = view.List.Nodes.Single(n => n.Group.Id == wet.Id);

        await view.List.RenameGroupCommand.ExecuteAsync(node);
        view.List.TreeNameEdit!.Node.Should().Be(node);
        await view.List.CommitTreeNameAsync("Wet Mix");

        (await StoredAsync(wet.Id)).Name.Should().Be("Wet Mix");
        (view.Form!.EditingName, view.Form.TabTitle, view.Form.HasUnsavedChanges).Should().Be(("Wet Mix", "Wet Mix", false));
    });

    [Test]
    public Task A_rename_in_the_list_over_another_pcs_save_is_refused_while_a_form_holds_changes() => UiThread.RunAsync(async () =>
    {
        var wet = await AddGroupAsync("Wet", 1);
        var view = await LoadedViewAsync();
        view.OpenRecord(wet.Id);
        view.Form!.EditingUseByHours = 6;
        await AnotherPcRenamesAsync(wet.Id, "Wetter");
        var node = view.List.Nodes.Single(n => n.Group.Id == wet.Id);

        await view.List.RenameGroupCommand.ExecuteAsync(node);
        await view.List.CommitTreeNameAsync("Wet Mix");

        view.Form!.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Wetter"));
        (await StoredAsync(wet.Id)).Name.Should().Be("Wetter");
        view.Form.EditingUseByHours.Should().Be(6, "what is typed stays");
    });

    [Test]
    public Task A_new_group_named_in_the_list_goes_into_the_form_and_its_row_ends_as_it_is_saved() => UiThread.RunAsync(async () =>
    {
        await AddGroupAsync("Main", 1);
        var view = await LoadedViewAsync();

        view.List.NewInList();
        view.List.TreeNameEdit!.InitialText.Should().Be("New group");
        await view.List.CommitTreeNameAsync("Glaze");

        (view.Form!.EditingName, view.Form.HasUnsavedChanges).Should().Be(("Glaze", true));
        await view.Form.SaveCommand.ExecuteAsync();

        view.List.Rows.Select(g => g.Name).Should().Equal("Main", "Glaze");
        view.List.Nodes.Should().NotContain(n => n.IsNew, "the new group's row goes as the group is saved");
    });

    private GroupsState CreateView() => new(new ComponentGroupRepository(CreateDbContextFactory()), new LoggerConfiguration().CreateLogger());

    private async Task<GroupsState> LoadedViewAsync()
    {
        var view = CreateView();
        await view.LoadCommand.ExecuteAsync();
        return view;
    }

    /// <summary>Another PC renames the group: a save of its own, which moves the row's xmin on.</summary>
    private async Task AnotherPcRenamesAsync(int id, string name)
    {
        await using var dbContext = CreateDbContext();
        var group = await dbContext.ComponentGroups.SingleAsync(g => g.Id == id, Cancellation);
        group.Name = name;
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private async Task<ComponentGroup> StoredAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ComponentGroups.AsNoTracking().SingleAsync(g => g.Id == id, Cancellation);
    }

    /// <summary>A mix weighing part of a batch into the group, as the Mixes screen saves one.</summary>
    private async Task AddPartAsync(int groupId)
    {
        await using var dbContext = CreateDbContext();
        dbContext.MixLineParts.Add(new MixLinePart { RmsSubAssemblyId = 10, RmsIngredientId = 1, GroupId = groupId, CachedName = "Flour" });
        await dbContext.SaveChangesAsync(Cancellation);
    }
}
