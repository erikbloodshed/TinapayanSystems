namespace TinapayanBMS.ApplicationCore.Planning;

/// <summary>
/// The Plan screen's table as it was left (RMS kept its Production Plan's the same way, 2026-10-29): its lines, half
/// batches, day, and the saved plan open with the name typed, so a restart opens on the same plan, changes and all.
/// The WPF app kept it in this Windows user's settings.json; the window opens it once in a New plan tab (ViewStateSeed).
/// </summary>
/// <param name="OpenPlanId">The saved plan open in the table; null when none is.</param>
/// <param name="HasChanges">The table had changes the open plan hasn't saved.</param>
public sealed record PlanDraft(
    IReadOnlyList<PlanDraftLine> Lines,
    bool HalfBatches,
    DateOnly? MakeOn,
    int? OpenPlanId,
    string PlanName,
    bool HasChanges);

/// <summary>A line of the table as it was left: a product, its units, and what was made and left over when typed.</summary>
public sealed record PlanDraftLine(int ProductId, string ProductName, decimal Units, decimal? MadeUnits, decimal? LeftoverUnits);
