using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Saving;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.UseCases.Data;

/// <summary>
/// Stock as CSV: out, the stock on hand by place (docs/adr/0049); in, opening stock, posted as one adjustment (ADJ) of Opening
/// movements once every line reads right, and not at all while any line is refused. The administrator's import is its
/// own approval: it's how a new warehouse's stock first comes in (docs/adr/0024).
/// </summary>
internal sealed class OpeningStock(
    SaveOnce once, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations, IStockReads reads,
    IStockAdjustmentRepository adjustments, IFormNumberSource numbers, IStockPoster stock, IChangeFeed changes, TimeProvider clock)
{
    public const string Remarks = "Opening stock, imported";
    public const string PostedSinceText = "The last file was already posted. Check Adjustments before importing another.";

    private static readonly string[] Columns = ["Item", "Location", "Sublocation", "Quantity", "Unit"];

    public async Task<string> ExportAsync(CancellationToken cancellationToken)
    {
        var byId = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var unitNames = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        return CsvLines.Write(
        [
            Columns,
            .. (await reads.AllStockAsync(cancellationToken)).Where(p => p.HoldsStock).Select(p => (string[])
            [
                byId[p.ItemId].Name, p.Location, p.Sublocation, CsvLines.Number(p.Quantity),
                unitNames.GetValueOrDefault(byId[p.ItemId].StandardUnitId, string.Empty),
            ]),
        ]);
    }

    public async Task<ImportResult> ImportAsync(DataImportRequest request, IReadOnlyList<CsvLine> lines, int userId, CancellationToken cancellationToken)
    {
        // The file sent again as its answer was lost isn't posted again (docs/adr/0054), nor refused for what was renamed since.
        // What was posted is never deleted.
        static Task<Standing> StandingOf(string number) => Task.FromResult(Standing.AsLeft);
        var texts = new SentAgainTexts(PostedSinceText, PostedSinceText);
        if (await once.FirstAnswerAsync(
            request.SaveKey, "import", request, DataWireJson.Default.DataImportRequest, StandingOf, texts, cancellationToken) is { } posted)
        {
            return new ImportResult(lines.Count, 0, [], posted);
        }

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
            return result with { Added = 0, Problems = [.. result.Problems, "Nothing was posted: correct the lines and import the file again."] };
        }

        var number = await once.RunAsync(
            request.SaveKey, "import", request, DataWireJson.Default.DataImportRequest, StandingOf,
            () => PostAsync(read, userId, today, cancellationToken), texts, cancellationToken);
        changes.Published(ChangeArea.StockControl, 0);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in read.Select(l => l.ItemId).Distinct())
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return new ImportResult(read.Count, 0, [], number);
    }

    // The adjustment, numbered and posted, each line's Before as the place held it; its number.
    private async Task<string> PostAsync(List<StockAdjustmentLine> read, int userId, DateOnly today, CancellationToken cancellationToken)
    {
        var held = (await reads.AllStockAsync(cancellationToken))
            .ToDictionary(p => (p.ItemId, p.LocationId, p.Sublocation.ToUpperInvariant()), p => p.Quantity);
        var adjustment = new StockAdjustment
        {
            Kind = AdjustmentKind.Adjustment, Status = AdjustmentStatus.Posted, AdjustedOn = today, Remarks = Remarks,
            Number = await numbers.TakeNumberAsync(FormNumbers.Adjustments, today.Year, cancellationToken),
            CreatedByUserId = userId, PostedByUserId = userId, PostedAt = clock.GetLocalNow().DateTime, Lines = read,
        };
        foreach (var line in read)
        {
            var key = (line.ItemId, line.LocationId, line.Sublocation.ToUpperInvariant());
            line.Before = held.GetValueOrDefault(key);
            held[key] = line.Before + line.Change;
        }

        var id = await adjustments.SaveAsync(adjustment, cancellationToken);
        await stock.PostAsync(
            [.. read.Select(l => new StockPosting(
                StockMovementType.Opening, l.ItemId, l.Change, null, new StockPlace(l.LocationId, l.Sublocation),
                FormNumbers.Adjustments, id, adjustment.Number, Remarks: Remarks))],
            userId,
            cancellationToken);
        return adjustment.Number;
    }

    // A line as an adjustment's line: the item by its name; the place; and the quantity in the unit named (the item's standard unit when none is), in standard units.
    private static StockAdjustmentLine Read(
        CsvLine line, IReadOnlyList<Item> known, IReadOnlyList<UnitOfMeasure> unitList, IReadOnlyList<Location> places, int sortOrder)
    {
        var name = line.Required("Item");
        var item = known.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessRuleException($"There is no item {name}.");
        if (!Receiving.ReceivingItems.IsStocked(item))
        {
            throw new BusinessRuleException(StockControlRules.NotStockedText(item.Name));
        }

        var locationName = line.Required("Location");
        var location = places.FirstOrDefault(l => string.Equals(l.Name, locationName, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessRuleException($"There is no location {locationName}.");
        if (!location.IsActive)
        {
            throw new BusinessRuleException($"{location.Name} is not in use, so no stock goes there.");
        }

        var quantity = CsvLine.Figure("Quantity", line.Required("Quantity"));
        if (quantity <= 0m)
        {
            throw new BusinessRuleException("Quantity is above 0: opening stock only brings stock in.");
        }

        return new StockAdjustmentLine
        {
            SortOrder = sortOrder, ItemId = item.Id, LocationId = location.Id, Sublocation = line.Value("Sublocation") ?? string.Empty,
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
            : id is not null && id == item.PurchasingUnitId && item.PurchasingFactor is { } purchased ? purchased
            : id is not null && id == item.IssuingUnitId && item.IssuingFactor is { } issued ? issued
            : throw new BusinessRuleException($"{unit} is not one of {item.Name}'s units.");
    }
}
