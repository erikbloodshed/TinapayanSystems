using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>Where a requisition is.</summary>
public enum RequisitionStep
{
    /// <summary>Issued here, and MMS hasn't said it has it: sent again until it does.</summary>
    ToSend,

    /// <summary>Waiting for someone in MMS to approve it.</summary>
    ToApprove,

    /// <summary>Approved; the warehouse releases it, or the rest of it.</summary>
    ToRelease,

    /// <summary>Lots released that a Storekeeper hasn't counted in at pre-weigh.</summary>
    ToCountIn,

    /// <summary>Everything released is counted in, or pre-weigh covered it all.</summary>
    Done,

    Rejected,

    Cancelled,
}

/// <summary>
/// The Material Requisition &amp; Transfer's rules (SOP-PRD-001, steps 11–13, controls C9 and C10): issued only for an
/// approved schedule, from its requirement; what pre-weigh's stock covers, and what's asked of the warehouse, whose own
/// people in TinapayanMMS approve and release it; counted in, never more than released.
/// </summary>
public static class RequisitionRules
{
    /// <summary>The unit the recipe copy has every ingredient in, and MMS's items have to be in.</summary>
    public const string Unit = "g";

    public static MmsRequisitionStatus? StatusOf(MaterialRequisition requisition) =>
        Enum.TryParse<MmsRequisitionStatus>(requisition.WarehouseStatus, out var status) ? status : null;

    public static bool AsksTheWarehouse(MaterialRequisition requisition) => requisition.Lines.Any(l => l.ToTransferGrams > 0m);

    public static RequisitionStep StepOf(MaterialRequisition requisition) => StatusOf(requisition) switch
    {
        _ when !AsksTheWarehouse(requisition) => RequisitionStep.Done,
        null => RequisitionStep.ToSend,
        _ when requisition.Releases.Any(r => r.CountedInAt is null) => RequisitionStep.ToCountIn,
        MmsRequisitionStatus.Draft or MmsRequisitionStatus.Submitted => RequisitionStep.ToApprove,
        MmsRequisitionStatus.Approved or MmsRequisitionStatus.PartlyReleased => RequisitionStep.ToRelease,
        MmsRequisitionStatus.Rejected => RequisitionStep.Rejected,
        MmsRequisitionStatus.Cancelled => RequisitionStep.Cancelled,
        _ => RequisitionStep.Done,
    };

    public static string StepText(RequisitionStep step) => step switch
    {
        RequisitionStep.ToSend => "Not sent yet",
        RequisitionStep.ToApprove => "To approve",
        RequisitionStep.ToRelease => "To release",
        RequisitionStep.ToCountIn => "To count in",
        RequisitionStep.Rejected => "Rejected",
        RequisitionStep.Cancelled => "Cancelled",
        _ => "Done",
    };

    /// <summary>What a sentence calls it: its number, or whose slip it is while it has none.</summary>
    public static string NameOf(MaterialRequisition requisition) => requisition.Number ?? $"{requisition.ScheduleNumber}'s requisition";

    /// <summary>Whether it still stands for its schedule: not once it's rejected, cancelled or closed short, when another can be issued.</summary>
    public static bool Stands(MaterialRequisition requisition) => StepOf(requisition) switch
    {
        RequisitionStep.Rejected or RequisitionStep.Cancelled => false,
        RequisitionStep.Done => StatusOf(requisition) != MmsRequisitionStatus.ClosedShort,
        _ => true,
    };

    /// <summary>Whether MMS may still have something to say of it.</summary>
    public static bool IsOpen(MaterialRequisition requisition) =>
        AsksTheWarehouse(requisition) && StatusOf(requisition) is MmsRequisitionStatus.Draft or MmsRequisitionStatus.Submitted or MmsRequisitionStatus.Approved
            or MmsRequisitionStatus.PartlyReleased or MmsRequisitionStatus.Rejected;

    /// <summary>Whether another slip took its place while the warehouse may still release it, or the rest of it: it's called off there.</summary>
    public static bool IsReplaced(MaterialRequisition requisition) =>
        requisition.ReplacedBy is not null && AsksTheWarehouse(requisition) && (StatusOf(requisition) is null || IsOpen(requisition));

    /// <summary>The materials the warehouse approved less of than was asked for.</summary>
    public static IReadOnlyList<MaterialRequisitionLine> Cut(MaterialRequisition requisition) => [.. requisition.Lines.Where(l => l.ApprovedGrams < l.ToTransferGrams)];

    /// <summary>Refuses a schedule that isn't approved (nothing is transferred before it is, C8), or a requirement of another revision.</summary>
    public static void EnsureCanIssue(SavedPlan plan, MaterialRequirement? requirement)
    {
        if (plan.ApprovedAt is null)
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber ?? plan.Name} is not approved: nothing is transferred before the Production Supervisor approves the schedule.");
        }

        if (requirement is null)
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber} has no Material Requirement for revision {plan.Revision}: calculate it on Requirements first.");
        }
    }

    /// <summary>
    /// The slip's lines: each material the requirement needs, taken from pre-weigh's stock in date on the day as far as it
    /// goes (<paramref name="preWeigh"/>, with what's released to it and not counted in yet), the rest to come from the warehouse.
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

    /// <summary>What's sent to MMS: the materials to come from the warehouse, needed on the production day.</summary>
    public static MmsRequest RequestFor(MaterialRequisition requisition) => new(
        DateOnly.FromDateTime(requisition.RequestedAt), requisition.ProductionDay, requisition.RequestedBy,
        $"For {requisition.ScheduleNumber}{(requisition.Shift is { } shift ? $", {shift}" : string.Empty)}{(requisition.SheetNumbers.Length == 0 ? string.Empty : $", {requisition.SheetNumbers}")}.",
        [.. requisition.Lines.Where(l => l.ToTransferGrams > 0m).Select(l => new MmsLine(l.RmsMaterialId, l.MaterialName, Unit, l.ToTransferGrams))]);

    /// <summary>
    /// How it stands, as MMS has just said: its number and status, and each lot released that isn't here yet. One here already
    /// stays as it was counted in, as a release never changes.
    /// </summary>
    public static void Take(MaterialRequisition requisition, MmsRequisition said, DateTime at)
    {
        (requisition.Number, requisition.WarehouseStatus, requisition.WarehouseReason, requisition.DecidedBy, requisition.WarehouseReadAt) =
            (said.Number, said.Status.ToString(), said.Reason, said.DecidedBy, at);
        foreach (var line in requisition.Lines.Where(l => l.ToTransferGrams > 0m))
        {
            line.ApprovedGrams = said.Lines.FirstOrDefault(l => l.RmsMaterialId == line.RmsMaterialId)?.Approved;
        }

        var known = requisition.Releases.Select(r => r.MmsReleaseLineId).ToHashSet();
        requisition.Releases.AddRange(said.Released.Where(l => !known.Contains(l.ReleaseLineId)).Select(l => new MaterialRequisitionRelease
        {
            MmsReleaseLineId = l.ReleaseLineId, ReleaseNumber = l.ReleaseNumber, ReleasedOn = l.ReleasedOn, RmsMaterialId = l.RmsMaterialId, MaterialName = l.Name,
            LocationName = l.Location, Lot = l.LotNumber, Expiry = l.ExpiryDate ?? StockMovement.NoExpiry, ReleasedGrams = l.Quantity,
        }));
    }

    /// <summary>The lots released and not counted in.</summary>
    public static IReadOnlyList<MaterialRequisitionRelease> ToCountIn(MaterialRequisition requisition) => [.. requisition.Releases.Where(r => r.CountedInAt is null)];

    /// <summary>Refuses a count-in with a lot left out, below 0, or above what was released.</summary>
    public static void EnsureCountedIn(IReadOnlyList<MaterialRequisitionRelease> releases, IReadOnlyDictionary<int, decimal?> counts)
    {
        if (counts.Keys.Except(releases.Select(r => r.Id)).Any())
        {
            throw new BusinessRuleException("Some of it was counted in already, on another computer or screen. Refresh, then count in what is left.");
        }

        foreach (var release in releases)
        {
            if (!counts.TryGetValue(release.Id, out var counted) || counted is null)
            {
                throw new BusinessRuleException($"Count in {release.MaterialName}'s lot {release.Lot} too: type 0 if none of it came.");
            }

            if (counted < 0m || counted > release.ReleasedGrams)
            {
                throw new BusinessRuleException(
                    $"{release.MaterialName}'s lot {release.Lot}: count in between 0 and the {StockRules.Grams(release.ReleasedGrams)} released. More than that is settled with the P&W Officer before it is signed for.");
            }
        }
    }

    /// <summary>What count-ins found short and MMS hasn't been told of, a return for each.</summary>
    public static IReadOnlyList<(Guid Id, MmsReturn Missing)> ReturnsToSend(MaterialRequisition requisition) =>
    [
        .. requisition.Releases.Where(r => r is { ReturnId: not null, ReturnSentAt: null }).GroupBy(r => r.ReturnId!.Value).Select(short_ => (short_.Key, new MmsReturn(
            requisition.SourceId, DateOnly.FromDateTime(short_.First().CountedInAt!.Value), short_.First().CountedInBy!,
            [.. short_.Select(r => new MmsReturnLine(r.MmsReleaseLineId, r.ReleasedGrams - r.CountedInGrams!.Value))]))),
    ];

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
