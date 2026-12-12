using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>Failure: what a screen says when something failed, a rule's refusal in its own words.</summary>
public class FailureTests
{
    [Test]
    public void A_rules_refusal_is_shown_as_written_and_is_the_users_to_put_right()
    {
        var failure = Failure.Of(new BusinessRuleException("Nobody approves what they raised."));

        failure.Should().Be(new Failure("Nobody approves what they raised.", IsRejection: true));
    }

    [Test]
    public void A_bug_is_still_shown_with_the_first_line_of_what_it_said()
    {
        var failure = Failure.Of(new InvalidOperationException("Sequence contains no elements\nat somewhere"));

        failure.IsRejection.Should().BeFalse();
        failure.Text.Should().Be("Something went wrong, and the details went to the log: Sequence contains no elements");
    }

    [Test]
    public void A_timeout_says_to_try_again()
    {
        Failure.Of(new TimeoutException()).Should().Be(new Failure(Failure.TimedOutText, IsRejection: false));
    }
}
