using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Infrastructure.Services;

namespace TinapayanPreweigh.Infrastructure.Tests.Services;

/// <summary>The settings file, in a folder of each test's own. No database.</summary>
public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "preweigh-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void With_nothing_saved_the_Recipe_API_is_looked_for_on_this_PC()
    {
        new JsonSettingsStore(_folder).LoadRms().Should().Be(RmsSettings.Default);
    }

    [Fact]
    public void What_was_saved_is_read_back()
    {
        new JsonSettingsStore(_folder).SaveRms(new RmsSettings("http://office-pc:5290", "s3cret"));

        new JsonSettingsStore(_folder).LoadRms().Should().Be(new RmsSettings("http://office-pc:5290", "s3cret"));
    }

    [Fact]
    public void A_file_that_cant_be_read_gives_the_defaults()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ not json");

        new JsonSettingsStore(_folder).LoadRms().Should().Be(RmsSettings.Default);
    }

    [Fact]
    public void The_plan_table_is_kept_beside_the_address_and_neither_save_loses_the_other()
    {
        var store = new JsonSettingsStore(_folder);
        var draft = new PlanDraft([new PlanDraftLine(10, "Pandesal", 300m, 290m, 12m)], true, new DateOnly(2026, 11, 7), 4, "Saturday", true);

        store.SaveRms(new RmsSettings("http://office-pc:5290", null));
        store.SavePlanDraft(draft);
        store.SaveRms(new RmsSettings("http://office-pc:5290", "s3cret"));

        var read = new JsonSettingsStore(_folder);
        read.LoadRms().Should().Be(new RmsSettings("http://office-pc:5290", "s3cret"));
        read.LoadPlanDraft()!.Lines.Should().Equal(draft.Lines);
        read.LoadPlanDraft()!.Should().Match<PlanDraft>(d => d.HalfBatches && d.MakeOn == new DateOnly(2026, 11, 7) && d.OpenPlanId == 4 && d.HasChanges);

        read.SavePlanDraft(null);
        new JsonSettingsStore(_folder).LoadPlanDraft().Should().BeNull();
        new JsonSettingsStore(_folder).LoadRms().Key.Should().Be("s3cret");
    }

    [Fact]
    public void The_Vim_keys_start_off_and_are_kept_beside_the_rest()
    {
        var store = new JsonSettingsStore(_folder);
        store.LoadVimKeys().Should().BeFalse();
        store.SaveRms(new RmsSettings("http://office-pc:5290", null));

        store.SaveVimKeys(true);
        store.SavePlanDraft(new PlanDraft([], false, null, null, string.Empty, false));

        var read = new JsonSettingsStore(_folder);
        read.LoadVimKeys().Should().BeTrue("saving the plan's table kept it");
        read.LoadRms().Address.Should().Be("http://office-pc:5290");
        read.SaveVimKeys(false);
        new JsonSettingsStore(_folder).LoadVimKeys().Should().BeFalse();
    }
}
