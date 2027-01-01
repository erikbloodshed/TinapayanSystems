using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class StaffRulesTests
{
    private static readonly StaffMember[] Staff =
    [
        new() { Name = "Ben Cruz", Roles = StaffRoles.ProductionSupervisor | StaffRoles.QualityAssurance },
        new() { Name = "Ana Reyes", Roles = StaffRoles.ProductionPlanner },
        new() { Name = "Dan Lim", Roles = StaffRoles.ProductionSupervisor, IsActive = false },
    ];

    [Test]
    public void A_member_needs_a_name_and_a_role()
    {
        var member = new StaffMember { Name = " Ana Reyes ", Roles = StaffRoles.LineLead };

        StaffRules.EnsureValid(member);

        member.Name.Should().Be("Ana Reyes");
        ((Action)(() => StaffRules.EnsureValid(new StaffMember { Name = " ", Roles = StaffRoles.LineLead }))).Should().Throw<BusinessRuleException>()
            .WithMessage("Give the member of staff a name.");
        ((Action)(() => StaffRules.EnsureValid(new StaffMember { Name = "Ana" }))).Should().Throw<BusinessRuleException>()
            .WithMessage("Select at least one of Ana's roles.");
    }

    [Test]
    public void Only_active_staff_holding_the_role_sign_for_it()
    {
        ((Action)(() => StaffRules.EnsureSigns(Staff, "ben cruz", StaffRoles.QualityAssurance, "decided for QA"))).Should().NotThrow();
        ((Action)(() => StaffRules.EnsureSigns(Staff, "Ana Reyes", StaffRoles.ProductionSupervisor, "approves"))).Should().Throw<BusinessRuleException>()
            .WithMessage("Ana Reyes is not an active Production Supervisor in Settings → Staff*");
        ((Action)(() => StaffRules.EnsureSigns(Staff, "Dan Lim", StaffRoles.ProductionSupervisor, "approves"))).Should().Throw<BusinessRuleException>();
        ((Action)(() => StaffRules.EnsureSigns(Staff, " ", StaffRoles.ProductionSupervisor, "approves the schedule"))).Should().Throw<BusinessRuleException>()
            .WithMessage("Select who approves the schedule: the Production Supervisor.");
    }

    [Test]
    public void A_picker_offers_the_active_holders_of_its_role_by_name() =>
        StaffRules.Holding(Staff, StaffRoles.ProductionSupervisor).Should().Equal("Ben Cruz");
}
