using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>Where a Batch Sheet is between weighing and the line (SOP-PRD-001, steps 14–17).</summary>
public enum SheetStep
{
    /// <summary>Not weighed yet, or not every line of its kits recorded.</summary>
    ToWeigh,

    /// <summary>Weighed and recorded: QA's check-weigh next (C11).</summary>
    ToCheck,

    /// <summary>QA found a kit wrong: its Storekeeper corrects it, and QA checks again.</summary>
    FailedCheck,

    /// <summary>Passed: the Production Supervisor releases both kits (C12).</summary>
    ToRelease,

    /// <summary>Released: the Line Lead signs for both kits.</summary>
    ToReceive,

    Received,

    /// <summary>Its schedule was revised.</summary>
    Voided,
}

/// <summary>
/// A Batch Sheet's steps after Prepare weighs it (SOP-PRD-001, steps 14–17): each kit (a pack of the batch) weighed and
/// recorded by a Storekeeper, line by line; QA's independent check-weigh (control C11), never by whoever weighed; the
/// Production Supervisor's release once QA has passed it (control C12); the Line Lead's receipt. A kit that fails goes back
/// to its Storekeeper and is checked again.
/// </summary>
public static class SheetStepRules
{
    public const int NoteMaxLength = 500;

    /// <summary>Where <paramref name="sheet"/> is, its kits <paramref name="kits"/> (the packs weighed against it).</summary>
    public static SheetStep StepOf(BatchSheet sheet, IReadOnlyCollection<Pack> kits) => sheet switch
    {
        { VoidedAt: not null } => SheetStep.Voided,
        { ReceivedAt: not null } => SheetStep.Received,
        { ReleasedAt: not null } => SheetStep.ToReceive,
        { CheckPassed: true } => SheetStep.ToRelease,
        _ when !IsRecorded(kits) => SheetStep.ToWeigh,
        { CheckPassed: false } => SheetStep.FailedCheck,
        _ => SheetStep.ToCheck,
    };

    /// <summary>"To weigh", "To check", "Failed check", "To release", "To receive", "Received", "Voided".</summary>
    public static string Describe(SheetStep step) => step switch
    {
        SheetStep.ToWeigh => "To weigh",
        SheetStep.ToCheck => "To check",
        SheetStep.FailedCheck => "Failed check",
        SheetStep.ToRelease => "To release",
        SheetStep.ToReceive => "To receive",
        _ => step.ToString(),
    };

    /// <summary>Every kit signed by its Storekeeper, and every line's actual weight and lot recorded.</summary>
    public static bool IsRecorded(IReadOnlyCollection<Pack> kits) =>
        kits.Count > 0 && kits.All(k => !string.IsNullOrWhiteSpace(k.WeighedBy) && k.Lines.All(l => l.ActualGrams is not null && !string.IsNullOrWhiteSpace(l.Lot)));

    /// <summary>Refuses recording a kit once it has passed, been released or voided, or a weight below 0.</summary>
    public static void EnsureCanRecord(BatchSheet sheet, IEnumerable<PackLine> lines)
    {
        EnsureStanding(sheet);
        if (sheet.CheckPassed == true)
        {
            throw new BusinessRuleException($"{sheet.Number} has passed QA's check-weigh, so its kits are kept as they were checked.");
        }

        if (lines.Any(l => l.ActualGrams < 0m))
        {
            throw new BusinessRuleException("An actual weight cannot be below 0.");
        }
    }

    /// <summary>
    /// Refuses a check-weigh before every kit is recorded, once passed, or by anyone who weighed one of its kits ("the
    /// person who weighs does not check-weigh", section 6).
    /// </summary>
    public static void EnsureCanCheck(BatchSheet sheet, IReadOnlyCollection<Pack> kits, string checkedBy, bool passed, string? note)
    {
        EnsureStanding(sheet);
        if (sheet.CheckPassed == true)
        {
            throw new BusinessRuleException($"{sheet.Number} has passed QA's check-weigh already.");
        }

        if (!IsRecorded(kits))
        {
            throw new BusinessRuleException($"Every kit of {sheet.Number} is recorded before it is check-weighed: each line's actual weight and lot, and who weighed it.");
        }

        if (kits.Any(k => string.Equals(k.WeighedBy?.Trim(), checkedBy.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException($"{checkedBy.Trim()} weighed one of its kits, so another person check-weighs it: the person who weighs does not check-weigh.");
        }

        if (passed && kits.SelectMany(k => k.Lines).Where(l => !IsWithinTolerance(l)).Select(l => l.IngredientName).ToList() is { Count: > 0 } outside)
        {
            throw new BusinessRuleException(
                $"{string.Join(", ", outside)} {(outside.Count == 1 ? "is" : "are")} outside {(outside.Count == 1 ? "its" : "their")} tolerance: fail the check, for the Storekeeper to weigh {(outside.Count == 1 ? "it" : "them")} again.");
        }

        if (!passed && string.IsNullOrWhiteSpace(note))
        {
            throw new BusinessRuleException("Specify what failed, for the kit's Storekeeper to correct.");
        }

        if (note?.Trim().Length > NoteMaxLength)
        {
            throw new BusinessRuleException($"Keep the note to {NoteMaxLength} characters.");
        }
    }

    /// <summary>
    /// Whether a recorded line's actual weight is within its tolerance of its target: true when it has no tolerance or no
    /// actual weight yet.
    /// </summary>
    public static bool IsWithinTolerance(PackLine line) =>
        line is not { TolerancePercent: { } tolerance, ActualGrams: { } actual }
        || Math.Abs(actual - line.Grams) <= line.Grams * tolerance / 100m;

    /// <summary>Refuses a release before QA has passed it, or a second one.</summary>
    public static void EnsureCanRelease(BatchSheet sheet)
    {
        EnsureStanding(sheet);
        if (sheet.CheckPassed != true)
        {
            throw new BusinessRuleException($"{sheet.Number} is released once QA has passed its check-weigh.");
        }

        if (sheet.ReleasedAt is not null)
        {
            throw new BusinessRuleException($"{sheet.Number} is released already.");
        }
    }

    /// <summary>Refuses a receipt before the release, or a second one.</summary>
    public static void EnsureCanReceive(BatchSheet sheet)
    {
        EnsureStanding(sheet);
        if (sheet.ReleasedAt is null)
        {
            throw new BusinessRuleException($"{sheet.Number}'s kits are received once the Production Supervisor has released them.");
        }

        if (sheet.ReceivedAt is not null)
        {
            throw new BusinessRuleException($"{sheet.Number} is received already.");
        }
    }

    private static void EnsureStanding(BatchSheet sheet)
    {
        if (sheet.VoidedAt is not null)
        {
            throw new BusinessRuleException($"{sheet.Number} was voided when its schedule was revised.");
        }
    }
}
