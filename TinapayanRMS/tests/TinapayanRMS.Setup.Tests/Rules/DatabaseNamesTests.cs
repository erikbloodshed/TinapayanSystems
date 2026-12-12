using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Windows;
using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.Setup.Tests.Rules;

/// <summary>
/// Setup's rules for a database's name (SetupPlanRules) against the app's own (DatabaseNameRules): setup references none of
/// the app's projects, so it holds a copy of them.
/// </summary>
public class DatabaseNamesTests
{
    [Test]
    public void The_names_setup_refuses_are_the_ones_the_apps_backups_and_tests_keep()
    {
        SetupPlanRules.ScratchSuffixes.Should().Equal(DatabaseNameRules.ScratchSuffixes);
        ReopenDatabaseUndo.MovedComment.Should().Be(BackupRules.MovedComment);
        SetupPlanRules.TestPrefixes(TinapayanRMSApp.Description).Should().Equal(DatabaseNameRules.TestPrefixes);
        SetupPlanRules.DatabaseNameProblem(TinapayanRMSApp.Description, new string('a', DatabaseNameRules.MaxLength)).Should().BeNull();
        SetupPlanRules.DatabaseNameProblem(TinapayanRMSApp.Description, new string('a', DatabaseNameRules.MaxLength + 1)).Should().NotBeNull();
    }

    [Test]
    public void The_copy_setup_keeps_while_it_updates_is_one_the_apps_lists_leave_out_and_no_database_may_be_named_as()
    {
        var at = new DateTime(2026, 12, 11, 14, 30, 5);
        foreach (var database in new[] { "tinapayanrms", new string('a', DatabaseNameRules.MaxLength) })
        {
            var copy = CopyDatabaseStep.CopyName(database, at);
            SetupPlanRules.IsSetupCopy(copy).Should().BeTrue(copy);
            DatabaseNameRules.IsSetupCopy(copy).Should().BeTrue(copy);
            DatabaseNameRules.IsScratch(copy).Should().BeTrue(copy);
            SetupPlanRules.DatabaseNameProblem(TinapayanRMSApp.Description, copy).Should().NotBeNull(copy);
        }
    }
}
