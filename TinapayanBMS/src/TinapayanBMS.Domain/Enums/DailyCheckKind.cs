namespace TinapayanBMS.Domain.Enums;

/// <summary>What a Daily Check Log entry checks (SOP-PRD-001, section 6).</summary>
public enum DailyCheckKind
{
    /// <summary>A scale weighed against its reference weight before the shift.</summary>
    Scale,

    /// <summary>A chiller's temperature, at the start of the shift and every few hours.</summary>
    Chiller,
}
