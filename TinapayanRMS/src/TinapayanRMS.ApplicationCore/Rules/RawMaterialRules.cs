using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.ApplicationCore.Rules;

public static class RawMaterialRules
{
    /// <summary>
    /// An ingredient's base unit is always the gram, so it has no BaseUnitId: recipes, BOMs and
    /// sub-assembly weights all add up grams. A packaging material picks its own base unit, and is
    /// always purchased — only an ingredient can be made from a BOM, whose math is in grams.
    /// </summary>
    public static void EnsureFieldsMatchType(RawMaterial material)
    {
        if (material.Type == RawMaterialType.Ingredient)
        {
            if (material.BaseUnitId is not null)
            {
                throw new BusinessRuleException("An ingredient's base unit is always the gram.");
            }

            return;
        }

        if (material.BaseUnitId is not > 0)
        {
            throw new BusinessRuleException("A packaging material needs a base unit.");
        }

        if (material.Source != RawMaterialSource.Purchased)
        {
            throw new BusinessRuleException("Only an ingredient can be made or linked; packaging is always purchased.");
        }
    }

    /// <summary>The widest check-weigh tolerance an ingredient can have, either way.</summary>
    public const decimal MaxTolerancePercent = 50m;

    /// <summary>
    /// The weight loss a made ingredient starts with when it's made on the Raw Materials screen or by Make In-House
    /// Ingredient: a small shrink is the normal case in the shop. Move to In-House starts at 0, so the product's cost doesn't move.
    /// </summary>
    public const decimal NewMadeWeightLossPercent = 3m;

    /// <summary>
    /// A Purchased material has no weight loss percent; its CostPerBaseUnit comes from its brand prices
    /// (ApplyBrandPrices below). A Made ingredient needs a weight loss percent and the sub-assembly it's made
    /// from — its cost comes from that recipe and its own add-ins instead (IngredientBomRules). A Linked ingredient
    /// needs the ingredient it's linked to and both shares — its cost is a share of that one's (LinkedCost). Only a
    /// linked one has link fields, and only a made one a sub-assembly.
    /// Every kind can have alternative units (RawMaterialUnit); only a purchased one is ever priced in them.
    /// </summary>
    public static void EnsureFieldsMatchSource(RawMaterial material)
    {
        if (material.Type == RawMaterialType.Packaging && (material.Allergens != Allergens.None || material.TolerancePercent is not null))
        {
            throw new BusinessRuleException("Only an ingredient has allergens and a check-weigh tolerance.");
        }

        if (material.TolerancePercent is <= 0m or > MaxTolerancePercent)
        {
            throw new BusinessRuleException($"Tolerance % must be above 0 and at most {MaxTolerancePercent}, or left empty.");
        }

        if (material.Source != RawMaterialSource.Linked
            && (material.LinkedToId is not null || material.WeightSharePercent is not null || material.CostSharePercent is not null))
        {
            throw new BusinessRuleException("Only a linked ingredient is linked to another.");
        }

        if (material.Source != RawMaterialSource.Made && material.SubAssemblyId is not null)
        {
            throw new BusinessRuleException("Only a made ingredient is made from a sub-assembly.");
        }

        switch (material.Source)
        {
            case RawMaterialSource.Purchased:
                if (material.WeightLossPercent is not null)
                {
                    throw new BusinessRuleException("A purchased material has no weight loss percent.");
                }

                break;

            case RawMaterialSource.Made:
                if (material.WeightLossPercent is not { } weightLossPercent)
                {
                    throw new BusinessRuleException("A made ingredient needs a weight loss percent.");
                }

                if (weightLossPercent is < 0 or >= 100)
                {
                    throw new BusinessRuleException("Weight loss percent must be at least 0 and less than 100.");
                }

                if (material.SubAssemblyId is not > 0)
                {
                    throw new BusinessRuleException("Pick the sub-assembly it's made from.");
                }

                break;

            case RawMaterialSource.Linked:
                if (material.WeightLossPercent is not null)
                {
                    throw new BusinessRuleException("A linked ingredient has no weight loss percent.");
                }

                if (material.LinkedToId is not > 0)
                {
                    throw new BusinessRuleException("Pick the ingredient it's linked to.");
                }

                EnsureValidShare(material.WeightSharePercent, "Weight share");
                EnsureValidShare(material.CostSharePercent, "Cost share");
                break;

            default:
                throw new BusinessRuleException($"Unknown source {material.Source}.");
        }
    }

    private static void EnsureValidShare(decimal? sharePercent, string label)
    {
        if (sharePercent is not (> 0 and <= 100))
        {
            throw new BusinessRuleException($"{label} must be above 0 and at most 100 percent.");
        }
    }

    /// <summary>
    /// A linked part's cost per base unit: the linked-to ingredient's, times the share of its cost the part
    /// carries, over the share of its weight the part is. An egg at ₱0.09 a gram gives egg white (70% of the
    /// weight, 30% of the cost) ₱0.0386 a gram and egg yolk (30%, 70%) ₱0.21. The part's true cost is the
    /// share of the linked-to ingredient's true cost, and its buffered cost the same share of the linked-to
    /// ingredient's (fixed) buffered cost.
    /// </summary>
    public static decimal LinkedCost(decimal linkedToCost, decimal weightSharePercent, decimal costSharePercent) =>
        linkedToCost * costSharePercent / weightSharePercent;

    /// <summary>A linked ingredient is a part of another ingredient: never of itself, and never of packaging.</summary>
    public static void EnsureValidLinkTarget(int id, int linkedToId, RawMaterialType linkedToType, string linkedToName)
    {
        if (id != 0 && id == linkedToId)
        {
            throw new BusinessRuleException("An ingredient can't be linked to itself.");
        }

        if (linkedToType != RawMaterialType.Ingredient)
        {
            throw new BusinessRuleException($"'{linkedToName}' is packaging, and an ingredient can only be linked to another ingredient.");
        }
    }

    /// <summary>
    /// The parts linked to one ingredient can't add up to more than all of it: together they take at most 100%
    /// of its weight and at most 100% of its cost. Less is fine — an egg's shell is neither white nor yolk.
    /// <paramref name="otherParts"/> are the ingredient's other linked parts, without the one being saved.
    /// </summary>
    public static void EnsureLinkSharesFit(
        string name,
        string linkedToName,
        decimal weightSharePercent,
        decimal costSharePercent,
        IReadOnlyList<(string Name, decimal WeightSharePercent, decimal CostSharePercent)> otherParts)
    {
        EnsureShareFits(name, linkedToName, "weight", weightSharePercent, [.. otherParts.Select(p => (p.Name, p.WeightSharePercent))]);
        EnsureShareFits(name, linkedToName, "cost", costSharePercent, [.. otherParts.Select(p => (p.Name, p.CostSharePercent))]);
    }

    private static void EnsureShareFits(
        string name, string linkedToName, string what, decimal sharePercent, IReadOnlyList<(string Name, decimal SharePercent)> otherParts)
    {
        var taken = otherParts.Sum(p => p.SharePercent);
        if (taken + sharePercent <= 100m)
        {
            return;
        }

        var takers = string.Join(", ", otherParts.Select(p => $"{p.Name} ({p.SharePercent:0.##}%)"));
        var verb = otherParts.Count == 1 ? "takes" : "take";
        throw new BusinessRuleException(
            $"{takers} already {verb} {taken:0.##}% of {linkedToName}'s {what}, so {name} can take at most {100m - taken:0.##}%.");
    }

    /// <summary>A material's type is set at creation and can never change afterwards: its recipe or packaging lines depend on it.</summary>
    public static void EnsureTypeUnchanged(RawMaterialType original, RawMaterialType updated)
    {
        if (original != updated)
        {
            throw new BusinessRuleException("A raw material's type can't change after it's created.");
        }
    }

    /// <summary>A material's source is set at creation and can never change afterwards.</summary>
    public static void EnsureSourceUnchanged(RawMaterialSource original, RawMaterialSource updated)
    {
        if (original != updated)
        {
            throw new BusinessRuleException("A raw material's source can't change after it's created.");
        }
    }

    /// <summary>Recipes — sub-assembly lines and a made ingredient's BOM — are made of ingredients only, since they add up grams.</summary>
    public static void EnsureUsableInRecipes(RawMaterialType type, string name)
    {
        if (type != RawMaterialType.Ingredient)
        {
            throw new BusinessRuleException($"'{name}' is packaging, and only ingredients can go in a recipe.");
        }
    }

    /// <summary>A product's packaging lines take packaging materials only.</summary>
    public static void EnsureUsableAsPackaging(RawMaterialType type, string name)
    {
        if (type != RawMaterialType.Packaging)
        {
            throw new BusinessRuleException($"'{name}' is an ingredient, and only packaging can go on a packaging line.");
        }
    }

    /// <summary>
    /// Recomputes CostPerBaseUnit from the brand prices: the one FindCostBrandPrice picks (the material's
    /// preferred supplier and brand, else the dearest) per base unit, its price divided by the base units in its pack (null
    /// for a price per base unit), so by default the material is costed at the most it's bought for. BufferedCostPerBaseUnit is a fixed amount the prices don't
    /// move: it's only worked out here (the cost with the material's buffer on top) the first time the
    /// material is priced, while it's still 0, and it goes back to 0 when no prices are left. After that
    /// it changes only when it's typed or recalculated on the screen. Call after the brand prices change. Returns the index
    /// of the brand price the cost came from.
    /// </summary>
    public static int? ApplyBrandPrices(
        RawMaterial material, IReadOnlyList<(int? SupplierId, string? Brand, decimal Price, decimal? BaseUnitsPerUnit)> brandPrices)
    {
        // Worked out at full precision and rounded only as it's stored, the buffered cost from the cost before rounding.
        var dearest = FindCostBrandPrice(brandPrices, material.PreferredSupplierId, material.PreferredBrand);
        var cost = dearest is { } index
            ? UnitConversionRules.CostPerBaseUnit(brandPrices[index].Price, brandPrices[index].BaseUnitsPerUnit)
            : 0m;
        material.CostPerBaseUnit = StoredCost(cost);
        if (dearest is null)
        {
            material.BufferedCostPerBaseUnit = 0m;
        }
        else if (material.BufferedCostPerBaseUnit == 0m)
        {
            material.BufferedCostPerBaseUnit = StoredCost(BufferedCost(cost, material.CostBufferPercent));
        }

        return dearest;
    }

    /// <summary>How many decimal places a material's two costs per base unit are stored to (RawMaterialConfiguration: decimal(28,20)).</summary>
    public const int StoredCostScale = 20;

    /// <summary>
    /// <paramref name="cost"/> as the database stores it: to 20 places, rounded half away from zero as PostgreSQL rounds a numeric.
    /// A stored cost is always set through this. Worked out in memory, a cost that doesn't come out even carries up to 28
    /// places (₱170 a pack of 240 is ₱0.708333… a piece), and compared with the stored one it would read as changed when
    /// nothing had: a Save would log the same price in price history again, and move the cost's date.
    /// </summary>
    public static decimal StoredCost(decimal cost) => decimal.Round(cost, StoredCostScale, MidpointRounding.AwayFromZero);

    /// <summary>ApplyBrandPrices for prices with brands and no suppliers.</summary>
    public static int? ApplyBrandPrices(RawMaterial material, IReadOnlyList<(string? Brand, decimal Price, decimal? BaseUnitsPerUnit)> brandPrices) =>
        ApplyBrandPrices(material, [.. brandPrices.Select(p => ((int?)null, p.Brand, p.Price, p.BaseUnitsPerUnit))]);

    /// <summary>ApplyBrandPrices for prices without brands: the dearest is the cost.</summary>
    public static int? ApplyBrandPrices(RawMaterial material, IReadOnlyList<(decimal Price, decimal? BaseUnitsPerUnit)> brandPrices) =>
        ApplyBrandPrices(material, [.. brandPrices.Select(p => ((int?)null, (string?)null, p.Price, p.BaseUnitsPerUnit))]);

    /// <summary>
    /// The index of the brand price a material's cost comes from: the dearest per base unit of the prices of
    /// <paramref name="preferredSupplierId"/> and <paramref name="preferredBrand"/> together (the same supplier, and the brand
    /// matched trimmed, whatever its case, none matching none); the dearest of them all when neither is preferred, or the pair
    /// preferred has no price. Null for no prices.
    /// </summary>
    public static int? FindCostBrandPrice(
        IReadOnlyList<(int? SupplierId, string? Brand, decimal Price, decimal? BaseUnitsPerUnit)> brandPrices,
        int? preferredSupplierId,
        string? preferredBrand)
    {
        if (IsPreferring(preferredSupplierId, preferredBrand))
        {
            List<int> ofPick = [.. Enumerable.Range(0, brandPrices.Count)
                .Where(i => IsSamePick(brandPrices[i].SupplierId, brandPrices[i].Brand, preferredSupplierId, preferredBrand))];
            if (FindDearestBrandPrice([.. ofPick.Select(i => (brandPrices[i].Price, brandPrices[i].BaseUnitsPerUnit))]) is { } dearestOfPick)
            {
                return ofPick[dearestOfPick];
            }
        }

        return FindDearestBrandPrice([.. brandPrices.Select(p => (p.Price, p.BaseUnitsPerUnit))]);
    }

    /// <summary>FindCostBrandPrice for prices with brands and no suppliers.</summary>
    public static int? FindCostBrandPrice(IReadOnlyList<(string? Brand, decimal Price, decimal? BaseUnitsPerUnit)> brandPrices, string? preferredBrand) =>
        FindCostBrandPrice([.. brandPrices.Select(p => ((int?)null, p.Brand, p.Price, p.BaseUnitsPerUnit))], null, preferredBrand);

    /// <summary>
    /// Whether the pair <paramref name="preferredSupplierId"/> and <paramref name="preferredBrand"/> is one of
    /// <paramref name="prices"/>', so the cost comes from it rather than from the dearest. False for none preferred.
    /// </summary>
    public static bool IsBrandPriced(IEnumerable<(int? SupplierId, string? Brand)> prices, int? preferredSupplierId, string? preferredBrand) =>
        IsPreferring(preferredSupplierId, preferredBrand)
        && prices.Any(p => IsSamePick(p.SupplierId, p.Brand, preferredSupplierId, preferredBrand));

    /// <summary>IsBrandPriced for brands with no suppliers.</summary>
    public static bool IsBrandPriced(IEnumerable<string?> brands, string? preferredBrand) =>
        IsBrandPriced(brands.Select(b => ((int?)null, b)), null, preferredBrand);

    /// <summary>Whether a supplier or a brand is picked for the cost to come from: neither means the dearest.</summary>
    public static bool IsPreferring(int? preferredSupplierId, string? preferredBrand) =>
        preferredSupplierId is not null || NormalizeBrand(preferredBrand) is not null;

    /// <summary>
    /// Whether a price's supplier and brand are the pair picked: the same supplier (none matching none), and the brand
    /// matched trimmed, whatever its case, none matching none.
    /// </summary>
    public static bool IsSamePick(int? supplierId, string? brand, int? pickedSupplierId, string? pickedBrand) =>
        supplierId == pickedSupplierId
        && string.Equals(NormalizeBrand(brand), NormalizeBrand(pickedBrand), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A supplier's name and a brand as the screen names them together: "Unibake from Divisoria Trading", or either alone;
    /// null for neither.
    /// </summary>
    public static string? SourceName(string? supplierName, string? brand) =>
        (NormalizeBrand(supplierName), NormalizeBrand(brand)) switch
        {
            ({ } s, { } b) => $"{b} from {s}",
            ({ } s, null) => s,
            (null, { } b) => b,
            _ => null,
        };

    /// <summary>
    /// The index of the brand price that costs the most per base unit (the first, on a tie), or null for
    /// none. ₱930 a 25 kg sack (₱0.0372/g) is dearer than ₱35 a kilo pack (₱0.035/g).
    /// </summary>
    public static int? FindDearestBrandPrice(IReadOnlyList<(decimal Price, decimal? BaseUnitsPerUnit)> brandPrices)
    {
        int? dearest = null;
        var highest = 0m;
        for (var i = 0; i < brandPrices.Count; i++)
        {
            var cost = UnitConversionRules.CostPerBaseUnit(brandPrices[i].Price, brandPrices[i].BaseUnitsPerUnit);
            if (dearest is null || cost > highest)
            {
                dearest = i;
                highest = cost;
            }
        }

        return dearest;
    }

    /// <summary>
    /// A material's name as it's saved: without spaces at either end, and refused when there's nothing else. PostgreSQL's
    /// collation counts a space at the end, so "Flour " would get past the unique index beside "Flour".
    /// </summary>
    public static string StoredName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length > 0 ? trimmed : throw new BusinessRuleException("Every raw material needs a name.");
    }

    /// <summary>A brand as it's saved: trimmed, and null when there's none.</summary>
    public static string? NormalizeBrand(string? brand) =>
        string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();

    /// <summary>
    /// A supplier's brand is priced once per pack: it can be bought by the 25 kg sack and the 1 kg pack, or in cases of 20
    /// and of 25 kg, but two prices for the same pack would leave it unclear which is current. Brands match whatever their
    /// case, and no supplier or brand is one too. Packs are the same when their unit (a unit of measure id, null for the
    /// base unit) and the base units they hold are. <paramref name="supplierNameOf"/> names a supplier in the refusal.
    /// </summary>
    public static void EnsureDistinctBrandPrices(
        IEnumerable<(int? SupplierId, string? Brand, int? PackUnitKey, decimal BaseUnitsPerPack)> brandPrices,
        Func<int, string?> supplierNameOf)
    {
        if (FindDuplicateBrandPrice(brandPrices) is { } duplicate)
        {
            throw DuplicateBrandPrice(duplicate.SupplierId is { } supplierId ? supplierNameOf(supplierId) : null, duplicate.Brand);
        }
    }

    /// <summary>The first supplier and brand <see cref="EnsureDistinctBrandPrices"/> refuses, priced twice for one pack; null for none.</summary>
    public static (int? SupplierId, string? Brand)? FindDuplicateBrandPrice(
        IEnumerable<(int? SupplierId, string? Brand, int? PackUnitKey, decimal BaseUnitsPerPack)> brandPrices) =>
        brandPrices
            .GroupBy(p => (p.SupplierId, Brand: NormalizeBrand(p.Brand)?.ToUpperInvariant(), p.PackUnitKey, p.BaseUnitsPerPack))
            .Where(g => g.Count() > 1)
            .Select(g => ((int? SupplierId, string? Brand)?)(g.First().SupplierId, g.First().Brand))
            .FirstOrDefault();

    /// <summary><see cref="EnsureDistinctBrandPrices"/>' refusal of a supplier, by name, and a brand priced twice for one pack.</summary>
    public static BusinessRuleException DuplicateBrandPrice(string? supplierName, string? brand) =>
        new(SourceName(supplierName, brand) is { } name
            ? $"'{name}' is priced twice for the same pack. Remove one."
            : "Two prices without a supplier or brand are for the same pack. Name them, or remove one.");

    /// <summary>
    /// How many base units a pack holds, from its contents as typed: <paramref name="quantity"/> of a unit holding
    /// <paramref name="baseUnitsPerContentsUnit"/> base units (1 for the base unit). 20 kg of an ingredient is 20,000 g.
    /// Refuses contents of 0 or less, and a unit that isn't the base unit or one that converts to it (null).
    /// </summary>
    public static decimal BaseUnitsPerPack(decimal quantity, decimal? baseUnitsPerContentsUnit)
    {
        if (quantity <= 0)
        {
            throw new BusinessRuleException("A pack's contents must be more than 0.");
        }

        return baseUnitsPerContentsUnit is { } size and > 0
            ? quantity * size
            : throw new BusinessRuleException("A pack's contents must be in the base unit, or a unit that converts to it.");
    }

    /// <summary>A brand price is always positive.</summary>
    public static void EnsureValidBrandPrice(decimal price)
    {
        if (price <= 0)
        {
            throw new BusinessRuleException("A brand's purchase price must be positive.");
        }
    }

    /// <summary>What one base unit of <paramref name="material"/> costs at <paramref name="basis"/>: its buffered cost, or its true cost.</summary>
    public static decimal CostPerBaseUnitAt(RawMaterial material, CostBasis basis) =>
        basis == CostBasis.Unbuffered ? material.CostPerBaseUnit : material.BufferedCostPerBaseUnit;

    /// <summary>A cost with a buffer on top: ₱0.05 with a 5% buffer is ₱0.0525.</summary>
    public static decimal BufferedCost(decimal cost, decimal bufferPercent) =>
        cost * (1 + bufferPercent / 100m);

    /// <summary>
    /// The buffer percent a material is stored with. A made ingredient's is always 0: its components' buffers are already inside its BOM rollup, so it adds none of its own, and since
    /// it has no buffer box on the screen a stale stored percent is normalised away by any save rather than
    /// rejected — which would leave it unsaveable. A linked ingredient takes the one it's linked to
    /// (<paramref name="inheritedBuffer"/>); anything else keeps what the form sent.
    /// </summary>
    public static decimal StoredCostBufferPercent(RawMaterialSource source, decimal? inheritedBuffer, decimal sent) =>
        source == RawMaterialSource.Made ? 0m : inheritedBuffer ?? sent;

    /// <summary>
    /// BufferedCost the other way round: the buffer that takes <paramref name="cost"/> to
    /// <paramref name="bufferedCost"/>. ₱930 buffered to ₱976.50 is a 5% buffer. The cost must be above 0.
    /// </summary>
    public static decimal CostBufferPercentOf(decimal cost, decimal bufferedCost) =>
        (bufferedCost / cost - 1) * 100m;

    /// <summary>
    /// The buffer percent a purchased material is meant to have: the one last typed for it, which every purchased material
    /// has (stored with each save; TargetBuffersUpgrade gave the older ones theirs). A made or linked ingredient has none,
    /// and reads as its buffer.
    /// </summary>
    public static decimal TargetBufferPercentOf(RawMaterial material) => material.TargetCostBufferPercent ?? material.CostBufferPercent;

    /// <summary>
    /// The buffer a purchased material's fixed buffered cost now makes over its dearest brand, in percent; null for one
    /// that isn't purchased, or has no price yet.
    /// </summary>
    public static decimal? CurrentBufferPercentOf(RawMaterial material) =>
        material.Source == RawMaterialSource.Purchased && material.CostPerBaseUnit > 0m && material.BufferedCostPerBaseUnit > 0m
            ? CostBufferPercentOf(material.CostPerBaseUnit, material.BufferedCostPerBaseUnit)
            : null;

    /// <summary>
    /// A purchased material whose buffer has worn below its target as its prices rose (Reports' Cost Buffers): by a tenth
    /// of a point or more, so a buffered cost typed to the centavo in a sack or a bag, which comes a hair under its percent
    /// (9.98% against 10%), isn't counted.
    /// </summary>
    public static bool IsBufferBelowTarget(RawMaterial material) =>
        CurrentBufferPercentOf(material) is { } now && AsShown(now) < AsShown(TargetBufferPercentOf(material));

    /// <summary>
    /// A purchased material that prices have risen past its fixed buffered cost (RawMaterial.BufferedCostPerBaseUnit): its
    /// buffer is below 0 by a tenth of a point or more, so a recipe costed at the buffered cost is costed under what it
    /// costs. A tenth of a point, as <see cref="IsBufferBelowTarget"/> counts, so a 0% buffer typed to the centavo isn't one.
    /// </summary>
    public static bool IsBufferedBelowCost(RawMaterial material) =>
        CurrentBufferPercentOf(material) is { } now && AsShown(now) < 0m;

    /// <summary>
    /// A buffer that has drifted from its target, either way, by a tenth of a point or more, as <see cref="IsBufferBelowTarget"/>
    /// counts it: the Raw Materials form's Re-apply Target shows.
    /// </summary>
    public static bool IsOffTarget(decimal bufferPercent, decimal targetPercent) => AsShown(bufferPercent) != AsShown(targetPercent);

    /// <summary>
    /// A buffer percent to the tenth of a point the buffer checks count in, rounded half away from zero as a number is when
    /// it's shown, so a buffer shown at its target is never counted off it.
    /// </summary>
    private static decimal AsShown(decimal bufferPercent) => Math.Round(bufferPercent, 1, MidpointRounding.AwayFromZero);

    /// <summary>A cost buffer is at least 0% (none) and at most 100% (double the cost).</summary>
    public static void EnsureValidCostBuffer(decimal bufferPercent)
    {
        if (bufferPercent is < 0 or > 100)
        {
            throw new BusinessRuleException("Cost buffer must be at least 0 and at most 100 percent.");
        }
    }

    /// <summary>A purchased material's fixed buffered cost can't be negative. It may be below the cost, once prices have risen past it.</summary>
    public static void EnsureValidBufferedCost(decimal bufferedCost)
    {
        if (bufferedCost < 0)
        {
            throw new BusinessRuleException("Buffered cost can't be negative.");
        }
    }

    /// <summary>
    /// A packaging material's base unit is the one unit it has without an alternative-unit row, so it
    /// can't also be one. An ingredient (<paramref name="baseUnitId"/> null) has the gram, which isn't
    /// a unit of measure row at all.
    /// </summary>
    public static void EnsureNotTheBaseUnit(int? baseUnitId, int unitOfMeasureId)
    {
        if (baseUnitId == unitOfMeasureId)
        {
            throw new BusinessRuleException("That's already the material's base unit.");
        }
    }

    /// <summary>
    /// A material can't be deleted while anything uses it: a recipe's line, a packaging set's, a product's packaging line
    /// or add-in, a made ingredient's add-in, or an ingredient linked to it. Names each, with how it uses the material, so
    /// the user knows where to take it out; the foreign keys' own refusal says only that it's in use elsewhere.
    /// </summary>
    public static void EnsureNotInUse(string name, IReadOnlyCollection<(string User, string How)> uses)
    {
        if (uses.Count == 0)
        {
            return;
        }

        var listed = string.Join(", ", uses
            .Distinct()
            .OrderBy(u => u.User, StringComparer.CurrentCultureIgnoreCase)
            .Select(u => $"{u.User} ({u.How})"));
        throw new BusinessRuleException($"{name} can't be deleted while it's used: {listed}. Take it out of them first.");
    }

    /// <summary>A material has each unit of measure at most once: two of its alternative units can't share one.</summary>
    public static void EnsureUnitNotAlreadyAdded(bool alreadyAdded)
    {
        if (alreadyAdded)
        {
            throw new BusinessRuleException("This material already has that unit.");
        }
    }

    /// <summary>
    /// A packaging material's alternative units, prices and packaging lines are all measured against
    /// its base unit, so it can only change while it has none of them.
    /// </summary>
    public static void EnsureBaseUnitCanChange(bool hasUnits, bool hasPrices, bool hasLines)
    {
        if (hasUnits || hasPrices || hasLines)
        {
            throw new BusinessRuleException(
                "The base unit can't change once the material has alternative units, prices or packaging lines, which are all measured in it.");
        }
    }

    /// <summary>
    /// The type of category a material goes in: a made ingredient in a Made one (In-House), any other ingredient in an
    /// ingredient one (Flour, Dairy), and packaging in a packaging one (Boxes, Labels). A material's type and source are
    /// both fixed, so this never changes for a saved one.
    /// </summary>
    public static RawMaterialCategoryType CategoryTypeFor(RawMaterialType type, RawMaterialSource source) => type switch
    {
        RawMaterialType.Packaging => RawMaterialCategoryType.Packaging,
        _ when source == RawMaterialSource.Made => RawMaterialCategoryType.Made,
        _ => RawMaterialCategoryType.Ingredient,
    };

    /// <summary>The type of material a category of <paramref name="categoryType"/> holds: a Made one holds ingredients.</summary>
    public static RawMaterialType MaterialTypeOf(RawMaterialCategoryType categoryType) =>
        categoryType == RawMaterialCategoryType.Packaging ? RawMaterialType.Packaging : RawMaterialType.Ingredient;

    /// <summary>A material goes in a category of its own type (<see cref="CategoryTypeFor"/>), and in no other.</summary>
    public static void EnsureCategoryMatchesType(
        RawMaterialType materialType, RawMaterialSource source, RawMaterialCategoryType categoryType, string categoryName)
    {
        var wanted = CategoryTypeFor(materialType, source);
        if (wanted != categoryType)
        {
            var (noun, home) = wanted switch
            {
                RawMaterialCategoryType.Made => ("made ingredient", "a Made category"),
                RawMaterialCategoryType.Packaging => ("packaging material", "a category for packaging"),
                _ => ("ingredient", "a category for ingredients"),
            };
            var what = categoryType == RawMaterialCategoryType.Made ? $"{CategoryNoun(categoryType)}, for made ingredients only" : CategoryNoun(categoryType);
            throw new BusinessRuleException($"{categoryName} is {what}. Put this {noun} in {home}.");
        }
    }

    /// <summary>
    /// A category's type can change only while every material in it can go in a category of the new type: an ingredient
    /// category of made ingredients alone can become a Made one, but nothing in it can become packaging.
    /// </summary>
    public static void EnsureCategoryTypeCanChange(string categoryName, RawMaterialCategoryType newType, int materialsThatDontFit)
    {
        if (materialsThatDontFit > 0)
        {
            var one = materialsThatDontFit == 1;
            throw new BusinessRuleException(
                $"{categoryName} has {materialsThatDontFit} material{(one ? "" : "s")} that can't go in {CategoryNoun(newType)}, so its type can't change. "
                + $"Move {(one ? "it" : "them")} to another category first.");
        }
    }

    private static string CategoryNoun(RawMaterialCategoryType type) => type switch
    {
        RawMaterialCategoryType.Made => "a Made category",
        RawMaterialCategoryType.Packaging => "a packaging category",
        _ => "an ingredient category",
    };
}
