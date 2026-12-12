using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Data;

/// <summary>
/// Stock as CSV: out, the stock on hand by lot and place; in, opening stock, posted as one adjustment (ADJ) of Opening
/// movements once every line reads right, and not at all while any line is refused. The administrator's import is its
/// own approval: it's how a new warehouse's stock first comes in (docs/adr/0024).
/// </summary>
internal sealed class OpeningStock(
    IUnitOfWork unitOfWork, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations, IStockReads reads,
    IStockAdjustmentRepository adjustments, IFormNumberSource numbers, IStockPoster stock, IChangeFeed changes, TimeProvider clock)
{
    public const string Remarks = "Opening stock, imported";

    private static readonly string[] Columns = ["Code", "Item", "Lot", "Expiry", "Location", "Sublocation", "Quantity", "Unit"];

    public async Task<string> ExportAsync(CancellationToken cancellationToken)
    {
        var byId = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var unitNames = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        return CsvLines.Write(
        [
            Columns,
            .. (await reads.AllLotsAsync(cancellationToken)).Select(l => (string[])
            [
                byId[l.ItemId].Code, byId[l.ItemId].Name, l.LotNumber, CsvLines.Day(l.ExpiryDate), l.Location, l.Sublocation, CsvLines.Number(l.Quantity),
                unitNames.GetValueOrDefault(byId[l.ItemId].StandardUnitId, string.Empty),
            ]),
        ]);
    }

    public async Task<ImportResult> ImportAsync(IReadOnlyList<CsvLine> lines, int userId, CancellationToken cancellationToken)
    {
        var known = await items.ListAsync(cancellationToken);
        var unitList = await units.GetAllAsync(cancellationToken);
        var places = await locations.GetAllAsync(cancellationToken);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        List<StockAdjustmentLine> read = [];
        var result = await CsvLines.EachLineAsync(lines, line =>
        {
            read.Add(Read(line, known, unitList, places, read.Count + 1));
            return Task.FromResult(true);
        });
        if (result.Problems.Count > 0)
        {
            return result with { Added = 0, Problems = [.. result.Problems, "Nothing was posted: put the lines right and import the file again."] };
        }

        var number = await unitOfWork.RunAsync(() => PostAsync(read, userId, today, cancellationToken), cancellationToken);
        changes.Published(ChangeArea.StockControl, 0);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in read.Select(l => l.ItemId).Distinct())
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return new ImportResult(read.Count, 0, [], number);
    }

    // The adjustment, numbered and posted, each line's lot found or opened and its Before as the place held it; its number.
    private async Task<string> PostAsync(List<StockAdjustmentLine> read, int userId, DateOnly today, CancellationToken cancellationToken)
    {
        var held = (await reads.AllLotsAsync(cancellationToken)).ToDictionary(l => (l.LotId, l.LocationId, l.Sublocation), l => l.Quantity);
        var adjustment = new StockAdjustment
        {
            Kind = AdjustmentKind.Adjustment, Status = AdjustmentStatus.Posted, AdjustedOn = today, Remarks = Remarks,
            Number = await numbers.TakeNumberAsync(FormNumbers.Adjustments, today.Year, cancellationToken),
            CreatedByUserId = userId, PostedByUserId = userId, PostedAt = clock.GetLocalNow().DateTime, Lines = read,
        };
        foreach (var line in read)
        {
            line.LotId = await stock.LotForAsync(line.ItemId, line.LotNumber, line.ExpiryDate, today, null, cancellationToken);
            var key = (line.LotId.Value, line.LocationId, line.Sublocation);
            line.Before = held.GetValueOrDefault(key);
            held[key] = line.Before + line.Change;
        }

        var id = await adjustments.SaveAsync(adjustment, cancellationToken);
        await stock.PostAsync(
            [.. read.Select(l => new StockPosting(
                StockMovementType.Opening, l.ItemId, l.LotId!.Value, l.Change, null, new StockPlace(l.LocationId, l.Sublocation),
                FormNumbers.Adjustments, id, adjustment.Number, Remarks: Remarks))],
            userId,
            cancellationToken);
        return adjustment.Number;
    }

    // A line as an adjustment's line: the item by its code, else its name; the lot ("OPENING" when none is named); the
    // place; and the quantity in the unit named (the item's standard unit when none is), in standard units.
    private static StockAdjustmentLine Read(
        CsvLine line, IReadOnlyList<Item> known, IReadOnlyList<UnitOfMeasure> unitList, IReadOnlyList<Location> places, int sortOrder)
    {
        var code = line.Value("Code") ?? string.Empty;
        var name = line.Value("Item") ?? string.Empty;
        var item = known.FirstOrDefault(i => code.Length > 0 && string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase))
            ?? known.FirstOrDefault(i => name.Length > 0 && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessRuleException(code.Length + name.Length == 0 ? "Name the item, by its Code or its Item name." : $"There's no item {(code.Length > 0 ? code : name)}.");
        var lot = line.Value("Lot") is { Length: > 0 } typed ? typed : "OPENING";
        var expiry = CsvLine.OptionalDay("Expiry", line.Value("Expiry") ?? string.Empty);
        if (item.TracksExpiry && expiry is null)
        {
            throw new BusinessRuleException($"{item.Name} tracks expiry, so give the lot's Expiry.");
        }

        var locationName = line.Required("Location");
        var location = places.FirstOrDefault(l => string.Equals(l.Name, locationName, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessRuleException($"There's no location {locationName}.");
        if (!location.IsActive)
        {
            throw new BusinessRuleException($"{location.Name} isn't in use, so no stock goes there.");
        }

        var quantity = CsvLine.Figure("Quantity", line.Required("Quantity"));
        if (quantity <= 0m)
        {
            throw new BusinessRuleException("Quantity is above 0: opening stock only brings stock in.");
        }

        return new StockAdjustmentLine
        {
            SortOrder = sortOrder, ItemId = item.Id, LotNumber = lot, ExpiryDate = expiry, LocationId = location.Id, Sublocation = line.Value("Sublocation") ?? string.Empty,
            Change = Math.Round(quantity * FactorOf(item, line.Value("Unit") ?? string.Empty, unitList), UnitConversionRules.Decimals, MidpointRounding.AwayFromZero),
        };
    }

    // How many standard units one of the unit named is, for this item: its standard unit, or its purchasing or issuing unit.
    private static decimal FactorOf(Item item, string unit, IReadOnlyList<UnitOfMeasure> unitList)
    {
        if (unit.Length == 0)
        {
            return 1m;
        }

        var id = unitList.FirstOrDefault(u => string.Equals(u.Abbreviation, unit, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Name, unit, StringComparison.OrdinalIgnoreCase))?.Id;
        return id == item.StandardUnitId ? 1m
            : id is not null && id == item.PurchasingUnitId && item.PurchasingFactor is { } bought ? bought
            : id is not null && id == item.IssuingUnitId && item.IssuingFactor is { } issued ? issued
            : throw new BusinessRuleException($"{unit} isn't one of {item.Name}'s units.");
    }
}
