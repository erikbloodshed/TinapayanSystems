using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// How the Mixes screen divides a line among the component groups: moving all of a group's part of it, or some grams of
/// it, to another group. A line keeps one part that takes its rest (in the first group unless moved), and a part with grams
/// in each other group it's split into; the parts it's saved as are what MixDivider reads.
/// </summary>
public static class MixLinePartRules
{
    /// <summary>
    /// The line's parts once <paramref name="grams"/> of what <paramref name="fromGroupId"/> holds of it, or all of it when
    /// null, has moved to <paramref name="toGroupId"/>, merged with any part already there. Moving all of the rest moves the
    /// rest itself; moving a part with grams into the rest's group gives it back to the rest. None when the line ends up
    /// whole in the first group. Refused unless the grams are above 0 and at most what the group holds of the line.
    /// </summary>
    /// <param name="parts">The line's parts as saved (MixDivider.PartsOf).</param>
    /// <param name="lineGrams">The line's grams in one batch.</param>
    /// <param name="firstGroupId">The first of the groups, where a line with no rest part of its own has its rest.</param>
    public static IReadOnlyList<LinePart> Move(
        IReadOnlyList<LinePart> parts, string ingredient, decimal lineGrams, int firstGroupId, int fromGroupId, int toGroupId, decimal? grams)
    {
        var rest = parts.FirstOrDefault(p => p.Grams is null)?.GroupId ?? firstGroupId;
        var fixedParts = parts.Where(p => p.Grams is not null).ToDictionary(p => p.GroupId, p => p.Grams!.Value);
        var holds = fromGroupId == rest ? lineGrams - fixedParts.Values.Sum() : fixedParts.GetValueOrDefault(fromGroupId);
        if (holds <= 0m)
        {
            throw new BusinessRuleException($"There is no {ingredient} in that group to move.");
        }

        var moving = grams ?? holds;
        if (moving <= 0m)
        {
            throw new BusinessRuleException("Move more than 0 g.");
        }

        if (moving > holds)
        {
            throw new BusinessRuleException(string.Create(CultureInfo.CurrentCulture, $"That group has only {holds:#,0.####} g of {ingredient} to move."));
        }

        if (toGroupId == fromGroupId)
        {
            return parts;
        }

        if (fromGroupId == rest && moving == holds)
        {
            // All of the rest moves: the group it goes to takes the rest from now on, any part it had of its own with it.
            rest = toGroupId;
            fixedParts.Remove(toGroupId);
        }
        else
        {
            if (fromGroupId != rest)
            {
                fixedParts[fromGroupId] -= moving;
                if (fixedParts[fromGroupId] == 0m)
                {
                    fixedParts.Remove(fromGroupId);
                }
            }

            if (toGroupId != rest)
            {
                fixedParts[toGroupId] = fixedParts.GetValueOrDefault(toGroupId) + moving;
            }
        }

        return Normalise(rest, fixedParts, firstGroupId);
    }

    /// <summary>
    /// The parts to save: none for a line whole in the first group, else the rest's part and one for each other group.
    /// The rest's group is saved even when it's the first, so reordering the groups later doesn't move the rest of a
    /// divided line onto one of its parts.
    /// </summary>
    private static IReadOnlyList<LinePart> Normalise(int rest, Dictionary<int, decimal> fixedParts, int firstGroupId) =>
        fixedParts.Count == 0 && rest == firstGroupId
            ? []
            : [new LinePart(rest, null), .. fixedParts.OrderBy(p => p.Key).Select(p => new LinePart(p.Key, p.Value))];
}
