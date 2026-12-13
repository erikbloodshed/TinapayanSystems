using System.Reflection;
using AwesomeAssertions;
using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanSMS.Components.Tests.Architecture;

/// <summary>
/// A screen's state, a part of one or a row takes at most <see cref="Limit"/> things through its constructor
/// (PLAN.md, Conventions): one that needs more is doing more than one job. One that takes more is listed with how many it
/// takes: a count may only go down, and is lowered here when it does, so the list only shrinks. As TinapayanRMS's.
/// </summary>
public class ConstructorDependencyTests
{
    private const int Limit = 6;

    private static readonly Dictionary<string, int> StillOver = new(StringComparer.Ordinal)
    {
    };

    [Test]
    public void A_screen_state_takes_at_most_six_things_through_its_constructor()
    {
        const BindingFlags constructors = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var counts = Codebase.WrittenTypes(Codebase.Presentation).Concat(Codebase.WrittenTypes(Codebase.SharedPresentation))
            .Where(type => type.IsClass && typeof(ObservableState).IsAssignableFrom(type))
            .Select(type => (Name: type.FullName!, Takes: type.GetConstructors(constructors).Select(c => c.GetParameters().Length).DefaultIfEmpty(0).Max()))
            .Where(type => type.Takes > Limit)
            .ToDictionary(type => type.Name, type => type.Takes, StringComparer.Ordinal);

        var problems = new List<string>();
        foreach (var (name, takes) in counts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var allowed = StillOver.GetValueOrDefault(name, Limit);
            if (takes > allowed)
            {
                problems.Add($"{name} takes {takes} things through its constructor where {allowed} are allowed: split its jobs into parts (IScreenPartHost)");
            }
            else if (takes < allowed)
            {
                problems.Add($"{name} takes {takes} now: lower StillOver to {takes}");
            }
        }

        problems.AddRange(StillOver.Keys
            .Where(name => !counts.ContainsKey(name))
            .Select(name => $"{name} takes {Limit} or fewer now: take it out of StillOver"));

        string.Join(Environment.NewLine, problems).Should().BeEmpty();
    }
}
