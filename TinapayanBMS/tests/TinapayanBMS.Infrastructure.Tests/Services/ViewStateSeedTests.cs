using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Infrastructure.Services;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Services;

/// <summary>
/// The view state's first values, from the settings.json the WPF app kept, in a folder of each test's own. And where the
/// Recipe API is kept in the view state. No database.
/// </summary>
public sealed class ViewStateSeedTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tinapayanbms-seed-" + Guid.NewGuid().ToString("N"));

    private string LegacyFile => Path.Combine(_folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Test]
    public void The_WPF_apps_address_key_Vim_keys_and_Plan_table_come_over()
    {
        // As the WPF app's JsonSettingsStore wrote it.
        WriteLegacy("""
            {
              "rms": { "address": "http://office-pc:5290", "key": "s3cret" },
              "plan": {
                "lines": [ { "productId": 10, "productName": "Pandesal", "units": 300, "madeUnits": 290, "leftoverUnits": 12 } ],
                "halfBatches": true, "makeOn": "2026-11-07", "openPlanId": 4, "planName": "Saturday", "hasChanges": true
              },
              "vimKeys": true
            }
            """);
        var viewState = new InMemoryViewStateStore();

        ViewStateSeed.Seed(viewState, LegacyFile);

        RmsSettings.ReadFrom(viewState).Should().Be(new RmsSettings("http://office-pc:5290", "s3cret"));
        viewState.ReadList(ViewStateSeed.VimKeysKey).Should().Equal("on");
        var table = ViewStateSeed.KeptPlanTable(viewState);
        table.Should().NotBeNull();
        table!.Lines.Should().Equal(new PlanDraftLine(10, "Pandesal", 300m, 290m, 12m));
        table.HalfBatches.Should().BeTrue();
        table.MakeOn.Should().Be(new DateOnly(2026, 11, 7));
        table.OpenPlanId.Should().Be(4);
        table.PlanName.Should().Be("Saturday");
        table.HasChanges.Should().BeTrue();
    }

    [Test]
    public void It_runs_once_so_a_later_change_in_the_window_isnt_taken_back()
    {
        WriteLegacy("""{ "rms": { "address": "http://office-pc:5290", "key": null } }""");
        var viewState = new InMemoryViewStateStore();
        ViewStateSeed.Seed(viewState, LegacyFile);

        new RmsSettings("http://bakery-pc:5290", null).WriteTo(viewState);
        ViewStateSeed.Seed(viewState, LegacyFile);

        RmsSettings.ReadFrom(viewState).Address.Should().Be("http://bakery-pc:5290");
    }

    [Test]
    public void With_no_file_or_one_that_cant_be_read_the_window_starts_as_on_a_new_PC()
    {
        var none = new InMemoryViewStateStore();
        ViewStateSeed.Seed(none, LegacyFile);

        Directory.CreateDirectory(_folder);
        File.WriteAllText(LegacyFile, "{ not json");
        var broken = new InMemoryViewStateStore();
        ViewStateSeed.Seed(broken, LegacyFile);

        RmsSettings.ReadFrom(none).Should().Be(RmsSettings.Default);
        none.ReadList(ViewStateSeed.VimKeysKey).Should().BeNull();
        ViewStateSeed.KeptPlanTable(none).Should().BeNull();
        RmsSettings.ReadFrom(broken).Should().Be(RmsSettings.Default);
    }

    [Test]
    public void An_empty_Plan_table_or_Vim_keys_left_off_bring_nothing()
    {
        WriteLegacy("""
            { "rms": null, "plan": { "lines": [], "halfBatches": false, "makeOn": null, "openPlanId": null, "planName": "", "hasChanges": false }, "vimKeys": false }
            """);
        var viewState = new InMemoryViewStateStore();

        ViewStateSeed.Seed(viewState, LegacyFile);

        ViewStateSeed.KeptPlanTable(viewState).Should().BeNull();
        viewState.ReadList(ViewStateSeed.VimKeysKey).Should().BeNull();
    }

    [Test]
    public void The_kept_Plan_table_is_forgotten_once_the_Plan_screen_has_it()
    {
        WriteLegacy("""
            { "plan": { "lines": [ { "productId": 10, "productName": "Pandesal", "units": 300 } ], "halfBatches": false, "planName": "", "hasChanges": true } }
            """);
        var viewState = new InMemoryViewStateStore();
        ViewStateSeed.Seed(viewState, LegacyFile);

        ViewStateSeed.ForgetKeptPlanTable(viewState);

        ViewStateSeed.KeptPlanTable(viewState).Should().BeNull();
    }

    [Test]
    public void The_Recipe_API_is_kept_as_its_address_then_its_key_and_read_back()
    {
        var viewState = new InMemoryViewStateStore();

        new RmsSettings("http://office-pc:5290", "s3cret").WriteTo(viewState);
        viewState.ReadList(RmsSettings.ViewStateKey).Should().Equal("http://office-pc:5290", "s3cret");
        RmsSettings.ReadFrom(viewState).Should().Be(new RmsSettings("http://office-pc:5290", "s3cret"));

        new RmsSettings("http://office-pc:5290", null).WriteTo(viewState);
        RmsSettings.ReadFrom(viewState).Should().Be(new RmsSettings("http://office-pc:5290", null));
        RmsSettings.ReadFrom(new InMemoryViewStateStore()).Should().Be(RmsSettings.Default);
    }

    private void WriteLegacy(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(LegacyFile, json);
    }
}
