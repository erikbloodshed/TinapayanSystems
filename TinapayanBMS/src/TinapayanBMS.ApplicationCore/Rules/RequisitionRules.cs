using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>Where a requisition is.</summary>
public enum RequisitionStep
{
    /// <summary>Issued; the P&amp;W Officer releases what's to be transferred.</summary>
    ToRelease,

    /// <summary>Released; a Storekeeper counts it in at pre-weigh.</summary>
    ToCountIn,

    /// <summary>Counted in, or nothing to transfer.</summary>
    Done,
}

/// <summary>
/// The Material Requisition &amp; Transfer's rules (SOP-PRD-001, steps 11–13, controls C9 and C10): issued only for an
/// approved schedule, from its requirement; what pre-weigh's stock covers, and what comes from primary storage; released
/// only as asked, earliest expiry first, of what's in date on the production day; counted in, never more than released.
/// </summary>
public static class RequisitionRules
{
    public static RequisitionStep StepOf(MaterialRequisition requisition) => requisition switch
    {
        { CountedInAt: not null } => RequisitionStep.Done,
        { ReleasedAt: not null } => RequisitionStep.ToCountIn,
        _ when requisition.Lines.All(l => l.ToTransferGrams == 0m) => RequisitionStep.Done,
        _ => RequisitionStep.ToRelease,
    };

    public static string StepText(RequisitionStep step) => step switch
    {
        RequisitionStep.ToRelease => "To release",
        RequisitionStep.ToCountIn => "To count in",
        _ => "Done",
    };

    /// <summary>Refuses a schedule that isn't approved (nothing is transferred before it is, C8), or a requirement of another revision.</summary>
    public static void EnsureCanIssue(SavedPlan plan, MaterialRequirement? requirement)
    {
        if (plan.ApprovedAt is null)
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber ?? plan.Name} isn't approved: nothing is transferred before the Production Supervisor approves the schedule.");
        }

        if (requirement is null)
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber} has no Material Requirement for revision {plan.Revision}: work it out on Requirements first.");
        }
    }

    /// <summary>
    /// The slip's lines: each material the requirement needs, taken from pre-weigh's stock in date on the day as far as it
    /// goes (<paramref name="preWeigh"/>), the rest to transfer from primary storage.
    /// </summary>
    public static IReadOnlyList<MaterialRequisitionLine> Lines(MaterialRequirement requirement, IReadOnlyDictionary<int, decimal> preWeigh) =>
    [
        .. requirement.Lines.Select((l, i) =>
        {
            var fromPreWeigh = Math.Min(l.RequiredGrams, Math.Max(0m, preWeigh.GetValueOrDefault(l.RmsMaterialId)));
            return new MaterialRequisitionLine
            {
                SortOrder = i, RmsMaterialId = l.RmsMaterialId, MaterialName = l.MaterialName, Kits = l.Kits, NeededGrams = l.RequiredGrams,
                FromPreWeighGrams = fromPreWeigh, ToTransferGrams = l.RequiredGrams - fromPreWeigh,
            };
        }),
    ];

    /// <summary>
    /// The lots to release (control C9): for each material to transfer, primary storage's lots in date on the production day,
    /// earliest expiry first, until it's covered. Refused, naming them all, when primary storage hasn't enough of any.
    /// </summary>
    public static IReadOnlyList<MaterialRequisitionRelease> Picks(MaterialRequisition requisition, IReadOnlyList<StockLot> primaryLots)
    {
        var picks = new List<MaterialRequisitionRelease>();
        var short_ = new List<string>();
        foreach (var line in requisition.Lines.Where(l => l.ToTransferGrams > 0m))
        {
            var left = line.ToTransferGrams;
            foreach (var lot in primaryLots
                .Where(l => l.MaterialId == line.RmsMaterialId && l.Grams > 0m && l.Expiry >= requisition.ProductionDay)
                .OrderBy(l => l.Expiry).ThenBy(l => l.LocationName, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Lot, StringComparer.CurrentCultureIgnoreCase))
            {
                if (left <= 0m)
                {
                    break;
                }

                var take = Math.Min(left, lot.Grams);
                picks.Add(new MaterialRequisitionRelease
                {
                    SortOrder = picks.Count, RmsMaterialId = line.RmsMaterialId, MaterialName = line.MaterialName, LocationId = lot.LocationId, LocationName = lot.LocationName, Lot = lot.Lot,
                    Expiry = lot.Expiry, ReleasedGrams = take,
                });
                left -= take;
            }

            if (left > 0m)
            {
                short_.Add($"{line.MaterialName} ({StockRules.Grams(left)} short)");
            }
        }

        return short_.Count == 0
            ? picks
            : throw new BusinessRuleException(
                $"Primary storage hasn't enough in date on the production day of {string.Join(", ", short_)}. Receive its purchase first, or tell the Production Planner today (section 8).");
    }

    /// <summary>Refuses a count-in with a lot left out, below 0, or above what was released.</summary>
    public static void EnsureCountedIn(MaterialRequisition requisition, IReadOnlyDictionary<int, decimal?> counts)
    {
        foreach (var release in requisition.Releases)
        {
            if (!counts.TryGetValue(release.Id, out var counted) || counted is null)
            {
                throw new BusinessRuleException($"Count in {release.MaterialName}'s lot {release.Lot} too: type 0 if none of it came.");
            }

            if (counted < 0m || counted > release.ReleasedGrams)
            {
                throw new BusinessRuleException(
                    $"{release.MaterialName}'s lot {release.Lot}: count in between 0 and the {StockRules.Grams(release.ReleasedGrams)} released. More than that is settled with the P&W Officer before it's signed for.");
            }
        }
    }

    /// <summary>A shift's name tidied, or null for none.</summary>
    public static string? TidyShift(string? shift)
    {
        var tidy = string.IsNullOrWhiteSpace(shift) ? null : shift.Trim();
        return tidy is null || tidy.Length <= MaterialRequisition.ShiftMaxLength
            ? tidy
            : throw new BusinessRuleException($"Keep the shift to {MaterialRequisition.ShiftMaxLength} characters.");
    }

    /// <summary>"BS-2026-0001 to BS-2026-0005", or the one, or none: the sheets a slip covers.</summary>
    public static string SheetsText(IReadOnlyList<string> numbers) => numbers.Count switch
    {
        0 => string.Empty,
        1 => numbers[0],
        _ => $"{numbers[0]} to {numbers[^1]}",
    };
}
