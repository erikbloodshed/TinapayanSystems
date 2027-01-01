using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>How a lot stands against its expiry on a given day.</summary>
public enum LotUrgency
{
    InDate,

    /// <summary>Within <see cref="StockRules.ExpiresSoonDays"/> days of its expiry.</summary>
    ExpiresSoon,

    /// <summary>Past its expiry: not counted as usable, and not used.</summary>
    Expired,
}

/// <summary>
/// The stock cards' rules (SOP-PRD-001, sections 5 and 7): who keeps pre-weigh's, what a loss must carry, and that nothing is taken from a lot beyond what it has.
/// </summary>
public static class StockRules
{
    /// <summary>A lot this close to its expiry is shown as expiring soon.</summary>
    public const int ExpiresSoonDays = 7;

    /// <summary>Who keeps pre-weigh's stock cards: the Storekeepers.</summary>
    public const StaffRoles Custodian = StaffRoles.DryStorekeeper | StaffRoles.WetStorekeeper;

    public const string CustodianName = "Dry or Wet Storekeeper";

    /// <summary>"d MMM yyyy", or "No expiry" for a lot that has none (StockMovement.NoExpiry).</summary>
    public static string ExpiryText(DateOnly expiry) => expiry == StockMovement.NoExpiry ? "No expiry" : expiry.ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    public static LotUrgency UrgencyOf(DateOnly expiry, DateOnly today) =>
        expiry < today ? LotUrgency.Expired
        : expiry.DayNumber - today.DayNumber <= ExpiresSoonDays ? LotUrgency.ExpiresSoon
        : LotUrgency.InDate;

    /// <summary>
    /// A lot as its label shows it, typed for a card that doesn't have it yet (the first count of what's on the shelf): its number,
    /// tidied, and an expiry that isn't past.
    /// </summary>
    public static string TidyNewLot(string lot, DateOnly expiry, DateOnly today)
    {
        var tidy = lot.Trim();
        if (tidy.Length is 0 or > StockMovement.LotMaxLength)
        {
            throw new BusinessRuleException($"Give the lot's number as its label shows it, at most {StockMovement.LotMaxLength} characters, so it can be traced.");
        }

        return expiry >= today ? tidy : throw new BusinessRuleException($"Lot {tidy} expired on {ExpiryText(expiry)}: discard it; do not count it in.");
    }

    /// <summary>A loss before it's posted (section 7): grams above 0, its reason, and QA's initials besides the custodian's.</summary>
    public static StockLoss TidyLoss(StockLoss loss)
    {
        if (loss.Grams <= 0m)
        {
            throw new BusinessRuleException("Give the grams lost, above 0.");
        }

        var reason = loss.Reason.Trim();
        if (reason.Length == 0)
        {
            throw new BusinessRuleException("Specify why it was lost: spilled, damaged, discarded, and how.");
        }

        if (reason.Length > StockMovement.TextMaxLength)
        {
            throw new BusinessRuleException($"Keep the reason to {StockMovement.TextMaxLength} characters.");
        }

        if (string.Equals(loss.By.Trim(), loss.ConfirmedBy.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("QA initials a loss, not the person who posts it: select another person to confirm it.");
        }

        return loss with { Reason = reason, By = loss.By.Trim(), ConfirmedBy = loss.ConfirmedBy.Trim(), Lot = loss.Lot.Trim() };
    }

    /// <summary>Refuses taking <paramref name="grams"/> from a lot that has only <paramref name="balance"/> left.</summary>
    public static void EnsureCanTake(decimal balance, decimal grams, string material, string lot, string location)
    {
        if (grams > balance)
        {
            throw new BusinessRuleException(
                $"{location}'s card has {Grams(Math.Max(balance, 0m))} of {material}, lot {lot}, so {Grams(grams)} cannot be taken from it. "
                + "If the shelf has more than the card, raise a Stock Adjustment Request for the difference.");
        }
    }

    public static string Grams(decimal grams) => grams.ToString("#,0.#", CultureInfo.CurrentCulture) + " g";
}
