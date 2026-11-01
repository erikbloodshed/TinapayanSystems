using System.Reactive.Linq;
using AwesomeAssertions;
using Serilog;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>The Groups screen against a real database: the groups and their form.</summary>
[Collection(DatabaseCollection.Name)]
public class GroupsViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ComponentGroup _main = null!, _dry = null!, _wet = null!;

    /// <summary>Main, Dry and Wet (12 hours); the dough weighs some of its sugar into Main.</summary>
    private async Task AddShopAsync()
    {
        _main = await AddGroupAsync("Main", 0);
        _dry = await AddGroupAsync("Dry", 1);
        _wet = await AddGroupAsync("Wet", 2, useByHours: 12);
        await new MixLinePartRepository(CreateDbContextFactory()).SetAsync(10, 104, [new(_dry.Id, null), new(_main.Id, 20m)], "Pandesal Dough: Sugar", Cancellation);
    }

    private GroupsViewModel CreateViewModel(bool confirm = true)
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        var viewModel = new GroupsViewModel(new ComponentGroupRepository(CreateDbContextFactory()), new LoggerConfiguration().CreateLogger());
        viewModel.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(confirm));
        return viewModel;
    }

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
    public async Task The_groups_are_listed_in_their_order()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Groups.Select(g => (g.Name, g.UseByText)).Should().Equal(("Main", "Keeps"), ("Dry", "Keeps"), ("Wet", "12 hours"));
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
    }

    [Fact]
    public async Task Editing_a_group_saves_its_name_order_and_use_by()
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
    public async Task A_group_no_mix_weighs_into_is_deleted_once_confirmed_and_one_in_use_is_refused()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.SelectedGroup = viewModel.Groups.Single(g => g.Id == _main.Id);
        await viewModel.DeleteCommand.Execute();
        viewModel.ErrorMessage.Should().Be("1 mix weighs part of a batch into Main. Move those parts to another group on the Mixes screen first.");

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
}
