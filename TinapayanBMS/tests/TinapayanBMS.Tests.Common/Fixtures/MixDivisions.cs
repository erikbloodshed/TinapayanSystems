using TinapayanBMS.ApplicationCore.Interfaces;

namespace TinapayanBMS.Tests.Common.Fixtures;

/// <summary>A test's own mixes divided, as the Mixes form saves them, a line at a time.</summary>
public static class MixDivisions
{
    /// <summary>
    /// Divides one line of a mix into <paramref name="parts"/> (none puts it back whole in the first group), saved over the
    /// mix as it's saved now, as a form opened just before would save it. <paramref name="cachedName"/> is the line's
    /// "mix: ingredient", which the parts keep.
    /// </summary>
    public static async Task SetAsync(
        this IMixLinePartRepository repository, int subAssemblyId, int ingredientId, IReadOnlyList<LinePart> parts, string cachedName,
        CancellationToken cancellationToken)
    {
        var (mix, ingredient) = cachedName.Split(": ", 2) is [var m, var i] ? (m, i) : (cachedName, cachedName);
        var opened = (await repository.GetMixAsync(subAssemblyId, cancellationToken)).Version;
        await repository.SaveMixAsync(subAssemblyId, mix, [new LineDivision(ingredientId, ingredient, parts)], opened, cancellationToken);
    }
}
