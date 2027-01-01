using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class DailyCheckRulesTests
{
    [Test]
    public void A_check_names_its_equipment_and_a_scale_its_reference_weight()
    {
        ((Action)(() => DailyCheckRules.EnsureValid(new DailyCheck { Kind = DailyCheckKind.Scale, Equipment = " ", Expected = 500m, IsWithin = true }))).Should()
            .Throw<BusinessRuleException>().WithMessage("Specify which scale was checked.");
        ((Action)(() => DailyCheckRules.EnsureValid(new DailyCheck { Kind = DailyCheckKind.Scale, Equipment = "Scale 1", IsWithin = true }))).Should()
            .Throw<BusinessRuleException>().WithMessage("Give the reference weight the scale was checked with.");
        ((Action)(() => DailyCheckRules.EnsureValid(new DailyCheck { Kind = DailyCheckKind.Chiller, Equipment = "Chiller A", Reading = 4m, IsWithin = true }))).Should()
            .NotThrow();
    }

    [Test]
    public void One_out_of_its_limit_says_what_was_done()
    {
        var check = new DailyCheck { Kind = DailyCheckKind.Chiller, Equipment = "Chiller A", Reading = 9m, IsWithin = false };

        ((Action)(() => DailyCheckRules.EnsureValid(check))).Should().Throw<BusinessRuleException>().WithMessage("Specify what was done: QA notified, and the material labelled HOLD.");
        check.ActionTaken = " QA notified; cream on HOLD ";
        DailyCheckRules.EnsureValid(check);
        check.ActionTaken.Should().Be("QA notified; cream on HOLD");
    }

    [Test]
    public void A_reviewed_day_is_kept_as_it_is() =>
        ((Action)(() => DailyCheckRules.EnsureOpen(new DailyCheckReview { ReviewedBy = "Carla Diaz" }))).Should().Throw<BusinessRuleException>()
            .WithMessage("Carla Diaz reviewed the day's checks already, so they are kept as they are.");
}
