using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A store's regular replenishment, on the same days each week (every Monday and Thursday): Generate makes a received order
/// from it for each of those days in a range, once per day however often it's run. Each still goes through the checks.
/// </summary>
public sealed class StandingOrder
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    public int StoreId { get; set; }

    public Store? Store { get; set; }

    /// <summary>What it's called in the list, "Branch 2 weekday bread".</summary>
    public string Name { get; set; } = string.Empty;

    public OrderDays Days { get; set; }

    /// <summary>The first day it's for.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>The last day it's for; null while it goes on.</summary>
    public DateOnly? EndDate { get; set; }

    public Fulfillment Fulfillment { get; set; }

    public TimeOnly? NeededAt { get; set; }

    public bool IsActive { get; set; } = true;

    public string? Notes { get; set; }

    public List<StandingOrderLine> Lines { get; set; } = [];

    /// <summary>PostgreSQL's xmin (SavedVersionRules).</summary>
    public uint Version { get; set; }
}
