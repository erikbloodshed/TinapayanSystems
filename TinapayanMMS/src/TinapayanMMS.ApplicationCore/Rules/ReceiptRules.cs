using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>What a receiving report's line needs of its item (ReceiptRules): its name, whether it expires, and its units.</summary>
public sealed record ReceivingItem(int Id, string Name, bool TracksExpiry, IReadOnlyDictionary<int, decimal> FactorsByUnit, string StandardUnit);

/// <summary>A receiving report as it's kept (docs/adr/0024): each field trimmed, each line checked, refused with why.</summary>
public static class ReceiptRules
{
    public const decimal MinTemperature = -60m;
    public const decimal MaxTemperature = 100m;

    /// <summary>
    /// Trims and checks <paramref name="receipt"/>, its lines in order: each line's unit one of its item's, its factor the
    /// one the item has now, its quantity above 0, its standard quantity worked out (4 decimals, half away from zero), an
    /// expiry where the item expires, a reason where it's rejected.
    /// </summary>
    public static void Normalize(Receipt receipt, IReadOnlyDictionary<int, ReceivingItem> items)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(items);
        if (receipt.SupplierId <= 0)
        {
            throw new BusinessRuleException("Pick the supplier it came from.");
        }

        receipt.Reference = TextRules.Optional(receipt.Reference, Receipt.ReferenceMaxLength, "the reference");
        receipt.Remarks = TextRules.Optional(receipt.Remarks, Receipt.RemarksMaxLength, "the remarks");
        if (receipt.Lines.Count == 0)
        {
            throw new BusinessRuleException("A receipt needs a line: the item that came in.");
        }

        for (var i = 0; i < receipt.Lines.Count; i++)
        {
            var line = receipt.Lines[i];
            var at = $"Line {i + 1}";
            line.SortOrder = i + 1;
            if (!items.TryGetValue(line.ItemId, out var item))
            {
                throw new BusinessRuleException($"{at}: pick the item.");
            }

            if (!item.FactorsByUnit.TryGetValue(line.UnitId, out var factor))
            {
                throw new BusinessRuleException($"{at}: {item.Name} isn't counted in that unit. Pick one of its own.");
            }

            if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"{at}: type how much of {item.Name} came, above 0.");
            }

            line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            line.UomFactor = factor;
            line.StandardQuantity = UnitConversionRules.ToStandard(line.Quantity, factor);
            line.LotNumber = TextRules.Optional(line.LotNumber, StockLot.LotNumberMaxLength, $"{at}'s lot number") ?? string.Empty;
            line.Sublocation = LocationRules.StoredSublocation(line.Sublocation);
            if (line.LocationId <= 0)
            {
                throw new BusinessRuleException($"{at}: pick where {item.Name} is put away.");
            }

            if (line.Temperature is < MinTemperature or > MaxTemperature)
            {
                throw new BusinessRuleException($"{at}: a temperature is from {MinTemperature} to {MaxTemperature} °C.");
            }

            line.RejectReason = line.IsRejected
                ? TextRules.Required(line.RejectReason, ReceiptLine.RejectReasonMaxLength, $"why {at.ToLowerInvariant()} was rejected")
                : null;
            if (!item.TracksExpiry)
            {
                line.ExpiryDate = null;
            }
            else if (line.ExpiryDate is null && !line.IsRejected)
            {
                throw new BusinessRuleException($"{at}: {item.Name} expires. Type its lot's expiry date.");
            }
        }
    }
}
