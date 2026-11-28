using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>How each mix's lines are divided into component groups.</summary>
public interface IMixLinePartRepository
{
    Task<IReadOnlyList<MixLinePart>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The groups, in their order, and every mix's parts, read together in one go: what a worksheet is divided by, so the
    /// packs Record Packs makes come from one moment's groups and division.
    /// </summary>
    Task<DivisionData> GetDivisionAsync(CancellationToken cancellationToken);

    /// <summary>One mix's parts, and the version its division was saved under: what a Mixes form opens.</summary>
    Task<SavedMixDivision> GetMixAsync(int subAssemblyId, CancellationToken cancellationToken);

    /// <summary>Each divided mix's version, by its RMS id: what a load reads to see which open form's mix was saved since.</summary>
    Task<IReadOnlyDictionary<int, uint>> GetVersionsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves a mix's division, the Mixes form's Save: each of <paramref name="lines"/> gets its own parts in place of what
    /// it had, all in one go (none puts the line back whole in the first group), and a line not among them, gone from RMS's
    /// recipe, keeps its parts. Refused (SavedSinceException) over a Save of the mix made since the form opened it at
    /// <paramref name="openedVersion"/>, null for a mix with no division saved then; refused too if a group is no longer there.
    /// </summary>
    /// <param name="mixName">The mix's name in RMS now, kept with the parts for when RMS no longer has it.</param>
    Task SaveMixAsync(int subAssemblyId, string mixName, IReadOnlyList<LineDivision> lines, uint? openedVersion, CancellationToken cancellationToken);
}

/// <summary>One part of a mix's line: its group, and its grams per batch, or null for the part that takes the rest.</summary>
public sealed record LinePart(int GroupId, decimal? Grams);

/// <summary>One line of a mix as the form divided it: its ingredient, and its parts, as MixLinePartRules leaves them.</summary>
public sealed record LineDivision(int IngredientId, string Ingredient, IReadOnlyList<LinePart> Parts);

/// <summary>The groups, in their order, and every mix's parts, as one read found them.</summary>
public sealed record DivisionData(IReadOnlyList<ComponentGroup> Groups, IReadOnlyList<MixLinePart> Parts);

/// <summary>A mix's division as saved: its parts, and the version they were saved under, null for a mix never divided.</summary>
public sealed record SavedMixDivision(IReadOnlyList<MixLinePart> Parts, uint? Version);
