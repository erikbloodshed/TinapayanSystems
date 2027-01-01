using System.Globalization;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>How one of an order's checks came out.</summary>
public enum CheckOutcome
{
    /// <summary>Passed.</summary>
    Passed,

    /// <summary>Doesn't stop the order, but the Production Planner must look: a late order, a high-risk product's limits.</summary>
    Warning,

    /// <summary>A high-risk product outside QA's limits: QA must decide before it's accepted.</summary>
    NeedsQa,

    /// <summary>Can't be accepted as ordered: offer an alternative, or close it as not accepted.</summary>
    Failed,
}

/// <summary>One check on an order and what it found, in the staff's words.</summary>
public sealed record OrderCheck(CheckOutcome Outcome, string Text);

/// <summary>
/// What an order is checked against.
/// </summary>
/// <param name="ProductsOnList">The current product list: the recipe copy's production-stage products, by id, with their names.</param>
/// <param name="Rules">Each product's rule (ProductRule), by its RMS id; a product with none has no notice, capacity or QA limit.</param>
/// <param name="AcceptedThatDay">The other accepted orders' units for the order's date, by product.</param>
/// <param name="CutOffTime">Settings → Orders' cut-off; null for none.</param>
public sealed record OrderCheckData(
    IReadOnlyDictionary<int, string> ProductsOnList,
    IReadOnlyDictionary<int, ProductRule> Rules,
    IReadOnlyDictionary<int, decimal> AcceptedThatDay,
    TimeOnly? CutOffTime)
{
    /// <summary>Nothing to check against: every product off the list.</summary>
    public static OrderCheckData Empty { get; } = new(new Dictionary<int, string>(), new Dictionary<int, ProductRule>(), new Dictionary<int, decimal>(), null);
}

/// <summary>
/// The checks SOP-PRD-001 makes before an order is accepted: control C1 (step 2: each product on the current list with a
/// clear quantity, the minimum notice met, the day's total within what the business can make) and control C2 (step 3: each
/// high-risk product against QA's limits, referred to QA when outside them). An order is accepted only when none fails
/// (OrderStatusRules.EnsureCanAccept); a warning is for the Production Planner to read.
/// </summary>
public static class OrderCheckRules
{
    /// <summary>The order's checks, in the order the SOP makes them, then each product's.</summary>
    public static IReadOnlyList<OrderCheck> Check(ProductionOrder order, OrderCheckData data)
    {
        List<OrderCheck> checks = [];
        if (order.Lines.Count == 0)
        {
            checks.Add(new(CheckOutcome.Failed, "Add the products ordered."));
        }

        if (order.NeededOn < DateOnly.FromDateTime(order.ReceivedAt))
        {
            checks.Add(new(CheckOutcome.Failed, $"It is needed on {Day(order.NeededOn)}, before it was received."));
        }

        if (data.CutOffTime is { } cutOff && order.ReceivedAt >= order.NeededOn.AddDays(-1).ToDateTime(cutOff))
        {
            checks.Add(new(CheckOutcome.Warning,
                $"Received after the {Time(cutOff)} cut-off the day before: it goes into the next production cycle unless the Production Supervisor agrees."));
        }

        var needed = order.NeededOn.ToDateTime(order.NeededAt ?? TimeOnly.MinValue);
        foreach (var line in order.Lines.GroupBy(l => l.ProductId).Select(g => (g.Key, Name: g.First().ProductName, Quantity: g.Sum(l => l.Quantity))))
        {
            checks.AddRange(CheckProduct(order, line.Key, line.Name, line.Quantity, needed, data));
        }

        if (checks.Count == 0)
        {
            checks.Add(new(CheckOutcome.Passed, "Every check passed."));
        }

        return checks;
    }

    /// <summary>The first check that stops the order being accepted, or null.</summary>
    public static OrderCheck? FirstBlocking(IReadOnlyList<OrderCheck> checks) =>
        checks.FirstOrDefault(c => c.Outcome is CheckOutcome.Failed or CheckOutcome.NeedsQa);

    private static IEnumerable<OrderCheck> CheckProduct(ProductionOrder order, int productId, string name, decimal quantity, DateTime needed, OrderCheckData data)
    {
        if (!data.ProductsOnList.TryGetValue(productId, out var listed))
        {
            yield return new(CheckOutcome.Failed, $"{name} is not on the current product list. Agree the line with the Main Store before anything is planned for it.");
            yield break;
        }

        name = listed;
        if (quantity <= 0m)
        {
            yield return new(CheckOutcome.Failed, $"{name} needs a quantity.");
            yield break;
        }

        if (!data.Rules.TryGetValue(productId, out var rule))
        {
            yield break;
        }

        if (rule.MinimumNoticeHours is { } noticeHours && (needed - order.ReceivedAt).TotalHours < noticeHours)
        {
            var earliest = order.ReceivedAt.AddHours(noticeHours);
            yield return new(CheckOutcome.Failed,
                $"{name} needs at least {Plural(noticeHours, "hour")} of notice. The earliest it can be ready is {Day(DateOnly.FromDateTime(earliest))}, {Time(TimeOnly.FromDateTime(earliest))}.");
        }

        var dayTotal = quantity + data.AcceptedThatDay.GetValueOrDefault(productId);
        if (rule.DailyCapacity is { } capacity && dayTotal > capacity)
        {
            var left = capacity - data.AcceptedThatDay.GetValueOrDefault(productId);
            yield return new(CheckOutcome.Failed,
                $"{name}: {Units(dayTotal)} on {Day(order.NeededOn)} with the orders accepted, over the {Units(capacity)} the business can make in a day. "
                + (left > 0m ? $"{Units(left)} can still be accepted, or split the delivery." : "None can still be accepted that day: offer another day."));
        }

        if (!rule.IsHighRisk)
        {
            yield break;
        }

        if (rule.MaxPerDay is { } maxPerDay && dayTotal > maxPerDay)
        {
            yield return order.QaDecision switch
            {
                QaDecision.Accept => new(CheckOutcome.Passed, $"{name} is over QA's {Units(maxPerDay)} a day; QA accepted it ({order.QaDecidedBy})."),
                QaDecision.AcceptWithConditions => new(CheckOutcome.Passed,
                    $"{name} is over QA's {Units(maxPerDay)} a day; QA accepted it with conditions ({order.QaDecidedBy}): {order.QaConditions}"),
                QaDecision.Decline => new(CheckOutcome.Failed, $"{name} is over QA's {Units(maxPerDay)} a day and QA declined it ({order.QaDecidedBy})."),
                _ => new(CheckOutcome.NeedsQa, $"{name} is high-risk, and {Units(dayTotal)} on {Day(order.NeededOn)} is over QA's {Units(maxPerDay)} a day: refer it to QA."),
            };
            yield break;
        }

        yield return new(CheckOutcome.Warning, $"{name} is high-risk: check it against QA's limits{Limits(rule)}. Refer it to QA if it is outside one.");
    }

    private static string Limits(ProductRule rule)
    {
        List<string> limits = [];
        if (rule.MaxHoursToCustomer is { } hours)
        {
            limits.Add($"at most {Plural(hours, "hour")} from production to the customer");
        }

        if (!string.IsNullOrWhiteSpace(rule.HoldingTemperature))
        {
            limits.Add($"held at {rule.HoldingTemperature}");
        }

        if (!string.IsNullOrWhiteSpace(rule.ChillerSpace))
        {
            limits.Add($"chiller space {rule.ChillerSpace}");
        }

        if (!string.IsNullOrWhiteSpace(rule.TransportNeeds))
        {
            limits.Add($"moved by {rule.TransportNeeds}");
        }

        return limits.Count == 0 ? string.Empty : ": " + string.Join("; ", limits);
    }

    internal static string Day(DateOnly date) => date.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    internal static string Time(TimeOnly time) => time.ToString("h:mm tt", CultureInfo.CurrentCulture);

    internal static string Units(decimal units) => units.ToString("#,0.##", CultureInfo.CurrentCulture);

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
