using System.Reactive.Linq;
using AwesomeAssertions;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>The title bar's Sync against a real database, RMS stood in for: what it says it copied, and when it fails.</summary>
[Collection(DatabaseCollection.Name)]
public class SyncViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 10, 31, 7, 42, 0);

    private readonly FakeRmsRecipeSource _rms = new();

    private SyncViewModel CreateViewModel()
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        var copy = new RecipeCopyRepository(CreateDbContextFactory());
        var clock = new TestClock(Now);
        return new SyncViewModel(new RmsSync(_rms, copy, clock), copy, clock, new LoggerConfiguration().CreateLogger());
    }

    private void AddShop()
    {
        _rms.Ingredients.Add(new(1, "Flour", 1, "Flour", "Purchased"));
        _rms.Mixes[10] = new(new(10, "Sweet Dough", 1, "Dough", 1, 1000m, null), [new(1, "Flour", 1000m, true)]);
        _rms.AddProduct(100, "Plain Roll", 10, 25m);
    }

    [Fact]
    public async Task Before_the_first_sync_it_says_so()
    {
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.SyncedText.Should().Be("Never synced from TinapayanRMS");
    }

    [Fact]
    public async Task Sync_says_what_it_copied_and_when()
    {
        AddShop();
        var viewModel = CreateViewModel();

        await viewModel.SyncCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("Synced from TinapayanRMS: 1 mix, 1 ingredient and 1 product.");
        viewModel.SyncedText.Should().StartWith("Synced today, ").And.EndWith(" · 1 mix");
        viewModel.IsSyncing.Should().BeFalse();
    }

    [Fact]
    public async Task A_quiet_sync_says_nothing_unless_it_fails()
    {
        AddShop();
        var viewModel = CreateViewModel();

        await viewModel.SyncQuietlyCommand.Execute();

        viewModel.SuccessMessage.Should().BeNull();
        viewModel.Last.Should().NotBeNull();
    }

    [Fact]
    public async Task A_sync_that_fails_says_why_and_keeps_the_last_copys_time()
    {
        AddShop();
        await SyncAsync(_rms, Now.AddDays(-1));
        _rms.Unavailable = new RmsUnavailableException("Couldn't reach TinapayanRMS at http://localhost:5290.");
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await viewModel.SyncQuietlyCommand.Execute();

        viewModel.ErrorMessage.Should().Be("Couldn't sync from TinapayanRMS: Couldn't reach TinapayanRMS at http://localhost:5290.");
        viewModel.SyncedText.Should().StartWith("Synced yesterday, ");
    }
}
