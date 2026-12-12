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
/// The stock cards' rules (SOP-PRD-001, sections 5 and 7): who keeps each store, what a receiving record and a loss must
/// carry, and that nothing is taken from a lot beyond what it has.
/// </summary>
public static class StockRules
{
    /// <summary>A lot this close to its expiry is shown as expiring soon.</summary>
    public const int ExpiresSoonDays = 7;

    public static string StoreName(StockStore store) => store == StockStore.Primary ? "Primary storage" : "Pre-weigh";

    /// <summary>Who keeps a store's stock cards: the P&amp;W Officer for primary storage, the Storekeepers for pre-weigh.</summary>
    public static StaffRoles CustodianOf(StockStore store) =>
        store == StockStore.Primary ? StaffRoles.PurchasingAndWarehouseOfficer : StaffRoles.DryStorekeeper | StaffRoles.WetStorekeeper;

    public static string CustodianName(StockStore store) => store == StockStore.Primary ? "P&W Officer" : "Dry or Wet Storekeeper";

    public static LotUrgency UrgencyOf(DateOnly expiry, DateOnly today) =>
        expiry < today ? LotUrgency.Expired
        : expiry.DayNumber - today.DayNumber <= ExpiresSoonDays ? LotUrgency.ExpiresSoon
        : LotUrgency.InDate;

    /// <summary>"2 bags", or "1.5 kg" when RMS gives no buy unit: grams as they're bought, for a receiving line or a purchase.</summary>
    public static string BuyText(decimal grams, string? buyUnit, decimal gramsPerBuyUnit)
    {
        if (string.IsNullOrWhiteSpace(buyUnit) || gramsPerBuyUnit <= 1m)
        {
            return (grams / 1000m).ToString("#,0.###", CultureInfo.CurrentCulture) + " kg";
        }

        var units = grams / gramsPerBuyUnit;
        var plural = units == 1m || buyUnit.EndsWith('s') ? string.Empty : "s";
        return units.ToString("#,0.##", CultureInfo.CurrentCulture) + " " + buyUnit + plural;
    }

    public static void EnsureValidLocation(StockLocation location)
    {
        location.Name = location.Name.Trim();
        if (location.Name.Length == 0)
        {
            throw new BusinessRuleException("Give the location a name.");
        }

        if (location.Name.Length > StockLocation.NameMaxLength)
        {
            throw new BusinessRuleException($"Keep the location's name to {StockLocation.NameMaxLength} characters.");
        }

        if (location.Id == StockLocation.PreWeighId && !location.IsActive)
        {
            throw new BusinessRuleException("The pre-weigh department is always in use: it can be renamed, but not set aside.");
        }

        if (location.Id != StockLocation.PreWeighId && location.Store != StockStore.Primary)
        {
            throw new BusinessRuleException("There's one pre-weigh department; every other location is in primary storage.");
        }
    }

    /// <summary>
    /// A delivery's record before it's posted (control C7): who supplied it, and for each line its material, grams, lot and
    /// expiry; a line passes only when it's in date on arrival, and a rejected line has its reason. Tidies what was typed.
    /// </summary>
    public static void EnsureValidReceipt(StockReceipt receipt, StockLocation location)
    {
        if (!location.IsActive)
        {
            throw new BusinessRuleException($"{location.Name} is set aside in Settings → Stock, so nothing is received into it.");
        }

        receipt.Supplier = receipt.Supplier.Trim();
        if (receipt.Supplier.Length == 0)
        {
            throw new BusinessRuleException("Name the supplier the delivery came from.");
        }

        if (receipt.Supplier.Length > StockReceipt.TextMaxLength)
        {
            throw new BusinessRuleException($"Keep the supplier's name to {StockReceipt.TextMaxLength} characters.");
        }

        receipt.DeliveryReference = Tidy(receipt.DeliveryReference, StockMovement.ReferenceMaxLength, "delivery receipt's number");
        receipt.Notes = Tidy(receipt.Notes, StockMovement.TextMaxLength, "notes");
        if (receipt.Lines.Count == 0)
        {
            throw new BusinessRuleException("Add what was delivered, a line for each material and lot.");
        }

        var arrived = DateOnly.FromDateTime(receipt.ReceivedAt);
        var seen = new HashSet<(int, string)>();
        foreach (var line in receipt.Lines)
        {
            EnsureValidLine(line, arrived);
            if (!seen.Add((line.RmsMaterialId, line.Lot.ToUpperInvariant())))
            {
                throw new BusinessRuleException($"{line.MaterialName}'s lot {line.Lot} is on two lines: put it on one.");
            }
        }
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
            throw new BusinessRuleException("Say why it was lost: spilled, damaged, thrown away, and how.");
        }

        if (reason.Length > StockMovement.TextMaxLength)
        {
            throw new BusinessRuleException($"Keep the reason to {StockMovement.TextMaxLength} characters.");
        }

        if (string.Equals(loss.By.Trim(), loss.ConfirmedBy.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("QA initials a loss, not whoever posts it: pick someone else to confirm it.");
        }

        return loss with { Reason = reason, By = loss.By.Trim(), ConfirmedBy = loss.ConfirmedBy.Trim(), Lot = loss.Lot.Trim() };
    }

    /// <summary>Refuses taking <paramref name="grams"/> from a lot that has only <paramref name="balance"/> left.</summary>
    public static void EnsureCanTake(decimal balance, decimal grams, string material, string lot, string location)
    {
        if (grams > balance)
        {
            throw new BusinessRuleException(
                $"{location}'s card has {Grams(Math.Max(balance, 0m))} of {material}, lot {lot}, so {Grams(grams)} can't be taken from it. "
                + "If the shelf has more than the card, raise a Stock Adjustment Request for the difference.");
        }
    }

    public static string Grams(decimal grams) => grams.ToString("#,0.#", CultureInfo.CurrentCulture) + " g";

    private static void EnsureValidLine(StockReceiptLine line, DateOnly arrived)
    {
        if (line.RmsMaterialId <= 0)
        {
            throw new BusinessRuleException("Pick the material of each line.");
        }

        if (line.Quantity <= 0m)
        {
            throw new BusinessRuleException($"Give the grams of {line.MaterialName} delivered, above 0.");
        }

        line.Lot = line.Lot.Trim();
        if (line.Lot.Length == 0)
        {
            throw new BusinessRuleException($"Give {line.MaterialName}'s lot number, as its label shows it, so it can be traced.");
        }

        if (line.Lot.Length > StockMovement.LotMaxLength)
        {
            throw new BusinessRuleException($"Keep {line.MaterialName}'s lot to {StockMovement.LotMaxLength} characters.");
        }

        line.RejectReason = Tidy(line.RejectReason, StockMovement.TextMaxLength, "reason");
        if (!line.IsAccepted && line.RejectReason is null)
        {
            throw new BusinessRuleException(
                $"Say why {line.MaterialName}'s lot {line.Lot} was rejected: short, wrong grade, warm, damaged, near its expiry.");
        }

        if (line.IsAccepted && line.Expiry < arrived)
        {
            throw new BusinessRuleException(
                $"{line.MaterialName}'s lot {line.Lot} expired on {line.Expiry.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}, before it arrived: reject it, with its reason.");
        }

        if (line.IsAccepted)
        {
            line.RejectReason = null;
        }
    }

    private static string? Tidy(string? text, int maxLength, string what)
    {
        var tidy = text?.Trim();
        if (string.IsNullOrEmpty(tidy))
        {
            return null;
        }

        return tidy.Length <= maxLength ? tidy : throw new BusinessRuleException($"Keep the {what} to {maxLength} characters.");
    }
}
