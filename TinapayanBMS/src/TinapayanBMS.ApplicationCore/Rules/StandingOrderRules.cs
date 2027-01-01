using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// Which days a standing order makes an order for, and what it must hold: TinapayanSOC's, for a store's replenishment.
/// Generate makes one received order a day for each date these give, skipping a date it has already made one for, so
/// running it twice over the same range makes nothing new.
/// </summary>
public static class StandingOrderRules
{
    /// <summary>The longest range Generate takes at once.</summary>
    public const int MaxRangeDays = 92;

    /// <summary>Whether <paramref name="days"/> holds <paramref name="day"/>.</summary>
    public static bool Includes(OrderDays days, DayOfWeek day) => (days & DayOf(day)) != 0;

    public static OrderDays DayOf(DayOfWeek day) => (OrderDays)(1 << (int)day);

    /// <summary>
    /// The dates from <paramref name="from"/> to <paramref name="to"/> (both included) <paramref name="standing"/> is for:
    /// on its days, from its start to its end, while it's active, less <paramref name="alreadyMade"/>.
    /// </summary>
    public static IReadOnlyList<DateOnly> DatesToMake(StandingOrder standing, DateOnly from, DateOnly to, IReadOnlySet<DateOnly> alreadyMade)
    {
        if (!standing.IsActive)
        {
            return [];
        }

        var start = from > standing.StartDate ? from : standing.StartDate;
        var end = standing.EndDate is { } last && last < to ? last : to;
        List<DateOnly> dates = [];
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            if (Includes(standing.Days, date.DayOfWeek) && !alreadyMade.Contains(date))
            {
                dates.Add(date);
            }
        }

        return dates;
    }

    /// <summary>Refuses a range that runs backwards or is longer than <see cref="MaxRangeDays"/>.</summary>
    public static void EnsureValidRange(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new BusinessRuleException("The range's last day cannot be before its first.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            throw new BusinessRuleException($"Generate orders for at most {MaxRangeDays} days at a time.");
        }
    }

    /// <summary>Refuses a standing order with no store, no name, no days, an end before its start, or a line with no product or quantity.</summary>
    public static void EnsureValid(StandingOrder standing)
    {
        standing.Name = standing.Name.Trim();
        standing.Notes = string.IsNullOrWhiteSpace(standing.Notes) ? null : standing.Notes.Trim();
        if (standing.StoreId <= 0)
        {
            throw new BusinessRuleException("Select the store the standing order is for.");
        }

        if (standing.Name.Length == 0)
        {
            throw new BusinessRuleException("Name the standing order.");
        }

        if (standing.Name.Length > StandingOrder.NameMaxLength)
        {
            throw new BusinessRuleException($"Keep its name to {StandingOrder.NameMaxLength} characters.");
        }

        if ((standing.Days & OrderDays.EveryDay) == OrderDays.None)
        {
            throw new BusinessRuleException("Select at least one day of the week.");
        }

        if (standing.EndDate is { } end && end < standing.StartDate)
        {
            throw new BusinessRuleException("Its last day cannot be before its first.");
        }

        foreach (var line in standing.Lines)
        {
            if (line.ProductId <= 0)
            {
                throw new BusinessRuleException("Each line needs a product.");
            }

            if (line.Quantity <= 0m)
            {
                throw new BusinessRuleException("Each line's quantity must be more than 0.");
            }
        }
    }

    /// <summary>The order number a standing order's order for <paramref name="date"/> is given: "Branch 2 weekday bread 2026-12-01".</summary>
    public static string OrderNumberFor(StandingOrder standing, DateOnly date)
    {
        var suffix = $" {date:yyyy-MM-dd}";
        var name = standing.Name.Length + suffix.Length > ProductionOrder.OrderNumberMaxLength
            ? standing.Name[..(ProductionOrder.OrderNumberMaxLength - suffix.Length)].TrimEnd()
            : standing.Name;
        return name + suffix;
    }

    /// <summary>The days as the screens write them: "Mon, Thu", "Every day", "Weekdays".</summary>
    public static string Describe(OrderDays days)
    {
        var each = days & OrderDays.EveryDay;
        if (each == OrderDays.EveryDay)
        {
            return "Every day";
        }

        if (each == OrderDays.Weekdays)
        {
            return "Weekdays";
        }

        string[] names = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
        return string.Join(", ", Enumerable.Range(0, 7).Where(i => Includes(days, (DayOfWeek)i)).Select(i => names[i]));
    }
}
