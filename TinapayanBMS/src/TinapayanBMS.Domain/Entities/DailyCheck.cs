using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// One line of the Daily Check Log: a scale's check against its reference weight, or a chiller's temperature, with whether
/// it was within its limit, what was done if not, and who checked. QA reviews the day's log.
/// </summary>
public sealed class DailyCheck
{
    public const int TextMaxLength = 200;

    public int Id { get; set; }

    public DateOnly Day { get; set; }

    public TimeOnly At { get; set; }

    public DailyCheckKind Kind { get; set; }

    /// <summary>The scale or chiller: "Scale 2", "Chiller A".</summary>
    public string Equipment { get; set; } = string.Empty;

    /// <summary>A scale's reference weight (g); a chiller's limit (°C).</summary>
    public decimal? Expected { get; set; }

    /// <summary>The scale's reading (g), or the chiller's temperature (°C).</summary>
    public decimal Reading { get; set; }

    /// <summary>Passed, or within its limit.</summary>
    public bool IsWithin { get; set; }

    /// <summary>What was done when it wasn't: another scale used and QA told; the material put on HOLD.</summary>
    public string? ActionTaken { get; set; }

    /// <summary>Who checked it.</summary>
    public string CheckedBy { get; set; } = string.Empty;
}

/// <summary>A day of the Daily Check Log reviewed by QA, after which its lines are kept as they are.</summary>
public sealed class DailyCheckReview
{
    public DateOnly Day { get; set; }

    public string ReviewedBy { get; set; } = string.Empty;

    public DateTime ReviewedAt { get; set; }
}
