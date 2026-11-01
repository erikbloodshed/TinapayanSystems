using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.ApplicationCore.Interfaces;

/// <summary>How each mix's lines are divided into component groups.</summary>
public interface IMixLinePartRepository
{
    Task<IReadOnlyList<MixLinePart>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the parts of one ingredient of one mix with <paramref name="parts"/>, all at once; none puts the line back
    /// whole in the first group. The parts are as MixLinePartRules leaves them.
    /// </summary>
    /// <param name="cachedName">The "mix: ingredient" name in RMS now, kept for when RMS no longer has it.</param>
    Task SetAsync(int subAssemblyId, int ingredientId, IReadOnlyList<LinePart> parts, string cachedName, CancellationToken cancellationToken);
}

/// <summary>One part of a mix's line: its group, and its grams per batch, or null for the part that takes the rest.</summary>
public sealed record LinePart(int GroupId, decimal? Grams);
