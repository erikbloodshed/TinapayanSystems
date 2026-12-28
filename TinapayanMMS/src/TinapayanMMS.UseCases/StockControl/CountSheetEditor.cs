using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Saving;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.UseCases.StockControl;

/// <summary>A count sheet as its list shows it.</summary>
public sealed record CountSheetSummary(int Id, string Number, CountSheetStatus Status, DateOnly CountedOn, string? Remarks, DateTime? UpdatedAt);

/// <summary>
/// A count sheet's line: an item at a place (docs/adr/0049), what was there when the count started, and what was counted, in its
/// standard unit.
/// </summary>
/// <param name="UnitId">The unit it's counted in, as the count started, with its factor (docs/adr/0060); null for the standard unit. Read, not saved.</param>
/// <param name="Packs">How many of that unit were counted; with <paramref name="Loose"/>, what Counted is worked out from.</param>
/// <param name="Loose">What was in opened packs, in the standard unit.</param>
public sealed record CountSheetLineDetail(
    int ItemId, int LocationId, string Sublocation, decimal? Snapshot, decimal? Counted,
    int? UnitId = null, decimal? UomFactor = null, decimal? Packs = null, decimal? Loose = null);

/// <summary>A count sheet as its form edits it.</summary>
public sealed record CountSheetDetail(
    int Id, string? Number, CountSheetStatus Status, DateOnly CountedOn, string? Remarks, string? CreatedBy, DateTime? StartedAt, string? CompletedBy,
    DateTime? CompletedAt, DateTime? UpdatedAt, IReadOnlyList<CountSheetLineDetail> Lines);

/// <param name="SaveKey">A new one's own, the same each time it's sent (docs/adr/0054).</param>
public sealed record CountSheetSaveRequest(CountSheetDetail Sheet, DateTime? OpenedSavedAt, Guid? SaveKey = null);

/// <summary>A count sheet's Cancel, of the version the form opened.</summary>
public sealed record CountSheetStep(int Id, DateTime? OpenedSavedAt);

/// <summary>The count sheets' reads, with Stock Control's View right.</summary>
public interface ICountSheetQueries
{
    Task<IReadOnlyList<CountSheetSummary>> ListAsync(CancellationToken cancellationToken);

    Task<CountSheetDetail> GetAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// A count sheet's steps, TinapayanHub's: Save (numbered CS-YYYY-#### as it's made), Start (the snapshot of what's on hand)
/// Complete, which posts what was counted less the snapshot, and Cancel, all with Stock Control's Edit right (docs/adr/0041).
/// </summary>
public interface ICountSheetEditor
{
    /// <summary>Saves it: an open sheet's lines, or an in-progress one's counts.</summary>
    Task<int> SaveAsync(CountSheetSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves it and starts the count: each line's snapshot is what's on hand at its place now.</summary>
    Task<int> StartAsync(CountSheetSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves the counts and completes it: each counted line's difference from its snapshot goes into or out of stock.</summary>
    Task<int> CompleteAsync(CountSheetSaveRequest request, CancellationToken cancellationToken);

    Task CancelAsync(CountSheetStep step, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ICountSheetQueries"/>
internal sealed class CountSheetQueries(ICountSheetRepository sheets, IUserRepository users, ICurrentUser current) : ICountSheetQueries
{
    public const string GoneText = "That count sheet isn't there any more.";

    public async Task<IReadOnlyList<CountSheetSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.StockControl);
        return [.. (await sheets.ListAsync(cancellationToken)).Select(s => new CountSheetSummary(s.Id, s.Number, s.Status, s.CountedOn, s.Remarks, s.UpdatedAt))];
    }

    public async Task<CountSheetDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.StockControl);
        var s = await sheets.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var names = await StockControlQueries.NamesAsync(users, cancellationToken);
        return new(
            s.Id, s.Number, s.Status, s.CountedOn, s.Remarks, names.GetValueOrDefault(s.CreatedByUserId), s.StartedAt,
            s.CompletedByUserId is { } by ? names.GetValueOrDefault(by) : null, s.CompletedAt, s.UpdatedAt,
            [.. s.Lines.Select(l => new CountSheetLineDetail(
                l.ItemId, l.LocationId, l.Sublocation, l.Snapshot, l.Counted, l.UnitId, l.UomFactor, l.Packs, l.Loose))]);
    }
}

/// <inheritdoc cref="ICountSheetEditor"/>
internal sealed class CountSheetEditor(
    IUnitOfWork unitOfWork, ICountSheetRepository sheets, IItemRepository items, IStockReads reads, IFormNumberSource numbers, IStockPoster stock, ICurrentUser current,
    IChangeFeed changes, TimeProvider clock, SaveOnce once) : ICountSheetEditor
{
    public async Task<int> SaveAsync(CountSheetSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var id = await OnceAsync(CountSheetStatus.Open, request, async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        return id;
    }

    public async Task<int> StartAsync(CountSheetSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var id = await OnceAsync(
            CountSheetStatus.InProgress, request,
            async () =>
            {
                var sheet = await PrepareAsync(request, user.Id, cancellationToken);
                if (sheet.Status != CountSheetStatus.Open)
                {
                    throw new BusinessRuleException($"{sheet.Number} is already {Words(sheet.Status)}.");
                }

                if (sheet.Lines.Count == 0)
                {
                    throw new BusinessRuleException("Add what's to be counted first: by item, or by location.");
                }

                // The unit each item is counted in goes with the snapshot: a change of the item after it is for the next count.
                var counting = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id, ItemRules.CountingUnitOf);
                foreach (var itemId in sheet.Lines.Select(l => l.ItemId).Distinct())
                {
                    var unit = counting.GetValueOrDefault(itemId);
                    var places = await reads.StockOfAsync(itemId, cancellationToken);
                    foreach (var line in sheet.Lines.Where(l => l.ItemId == itemId))
                    {
                        line.Snapshot = places.FirstOrDefault(p => p.LocationId == line.LocationId
                            && string.Equals(p.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase))?.Quantity ?? 0m;
                        (line.UnitId, line.UomFactor) = (unit?.UnitId, unit?.Factor);
                    }
                }

                sheet.Status = CountSheetStatus.InProgress;
                sheet.StartedAt = clock.GetLocalNow().DateTime;
                await sheets.SaveAsync(sheet, cancellationToken);
                return sheet.Id;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        return id;
    }

    // A new one is made once, however often its save is sent (docs/adr/0054).
    private Task<int> OnceAsync(CountSheetStatus left, CountSheetSaveRequest request, Func<Task<int>> save, CancellationToken cancellationToken) =>
        once.RunAsync(
            request.SaveKey, left, request, StockControlWireJson.Default.CountSheetSaveRequest, async id => (await sheets.FindAsync(id, cancellationToken))?.Status,
            save, cancellationToken);

    public async Task<int> CompleteAsync(CountSheetSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var (id, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                var sheet = await PrepareAsync(request, user.Id, cancellationToken);
                if (sheet.Status != CountSheetStatus.InProgress)
                {
                    throw new BusinessRuleException($"{sheet.Number} is {Words(sheet.Status)}: start the count before completing it.");
                }

                if (sheet.Lines.All(l => l.Counted is null))
                {
                    throw new BusinessRuleException("Type what was counted on at least one line.");
                }

                sheet.Status = CountSheetStatus.Completed;
                sheet.CompletedByUserId = user.Id;
                sheet.CompletedAt = clock.GetLocalNow().DateTime;
                await sheets.SaveAsync(sheet, cancellationToken);
                await stock.PostAsync([.. sheet.Lines.Select(l => StockControlRules.Posting(sheet, l)).OfType<StockPosting>()], user.Id, cancellationToken);
                return (sheet.Id, sheet.Lines.Select(l => l.ItemId).Distinct().ToList());
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return id;
    }

    public async Task CancelAsync(CountSheetStep step, CancellationToken cancellationToken)
    {
        var id = step.Id;
        AccessRules.EnsureCanEdit(current.User, AccessArea.StockControl);
        await unitOfWork.RunAsync(
            async () =>
            {
                var sheet = await sheets.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(CountSheetQueries.GoneText);
                if (sheet.Status is CountSheetStatus.Completed or CountSheetStatus.Cancelled)
                {
                    throw new BusinessRuleException($"{sheet.Number} is {Words(sheet.Status)}, so it can't be cancelled.");
                }

                SavedVersionRules.EnsureNotSavedSince(sheet.Number, sheet.UpdatedAt, step.OpenedSavedAt);
                sheet.Status = CountSheetStatus.Cancelled;
                await sheets.SaveAsync(sheet, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
    }

    internal static string Words(CountSheetStatus status) => status == CountSheetStatus.InProgress ? "in progress" : status.ToString().ToLowerInvariant();

    // The sheet as it's to be saved: a new one numbered; an open one's lines as sent; an in-progress one's lines kept, with
    // the counts sent for them.
    private async Task<CountSheet> PrepareAsync(CountSheetSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var d = request.Sheet;
        var lines = Lines(d.Lines);
        CountSheet sheet;
        if (d.Id == 0)
        {
            sheet = new CountSheet
            {
                Number = await numbers.TakeNumberAsync(FormNumbers.CountSheets, d.CountedOn.Year, cancellationToken),
                Status = CountSheetStatus.Open,
                CreatedByUserId = userId,
                Lines = Uncounted(lines),
            };
        }
        else
        {
            sheet = await sheets.FindAsync(d.Id, cancellationToken) ?? throw new BusinessRuleException(CountSheetQueries.GoneText);
            if (sheet.Status is CountSheetStatus.Completed or CountSheetStatus.Cancelled)
            {
                throw new BusinessRuleException($"{sheet.Number} is {Words(sheet.Status)}, so it can't change.");
            }

            SavedVersionRules.EnsureNotSavedSince(sheet.Number, sheet.UpdatedAt, request.OpenedSavedAt);
            if (sheet.Status == CountSheetStatus.Open)
            {
                sheet.Lines = Uncounted(lines);
            }
            else
            {
                foreach (var line in sheet.Lines)
                {
                    Count(line, lines.FirstOrDefault(l => SamePlace(l, line)));
                }
            }
        }

        sheet.CountedOn = d.CountedOn;
        sheet.Remarks = TextRules.Optional(d.Remarks, CountSheet.RemarksMaxLength, "the remarks");
        await sheets.SaveAsync(sheet, cancellationToken);
        return sheet;
    }

    // What was counted of a started sheet's line: in the unit it's counted in, the packs and the loose sent, and what they come to.
    private static void Count(CountSheetLine line, CountSheetLine? sent)
    {
        if (line.UomFactor is not { } factor)
        {
            line.Counted = sent?.Counted;
            return;
        }

        (line.Packs, line.Loose) = (sent?.Packs, sent?.Loose);
        line.Counted = StockControlRules.CountedOf(line.Packs, line.Loose, factor);
        EnsureCountable(line.SortOrder, line.Counted);
    }

    private static void EnsureCountable(int lineNumber, decimal? quantity)
    {
        if (quantity is < 0m or > ItemRules.MaxQuantity)
        {
            throw new BusinessRuleException($"Line {lineNumber}: type what was counted, from 0 up.");
        }
    }

    private static decimal? Rounded(decimal? quantity) =>
        quantity is { } q ? Math.Round(q, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero) : null;

    // A sheet not started yet keeps no count: there's no snapshot to count against, and a count typed before the start
    // could be in a standard unit its item has changed from since (docs/adr/0044); the window types none until then.
    private static List<CountSheetLine> Uncounted(List<CountSheetLine> lines)
    {
        foreach (var line in lines)
        {
            (line.Counted, line.Packs, line.Loose) = (null, null, null);
        }

        return lines;
    }

    private static List<CountSheetLine> Lines(IReadOnlyList<CountSheetLineDetail> sent)
    {
        var lines = new List<CountSheetLine>();
        foreach (var l in sent)
        {
            var line = new CountSheetLine
            {
                SortOrder = lines.Count + 1, ItemId = l.ItemId, LocationId = l.LocationId, Sublocation = (l.Sublocation ?? string.Empty).Trim(),
                Counted = Rounded(l.Counted), Packs = Rounded(l.Packs), Loose = Rounded(l.Loose),
            };
            if (line.ItemId <= 0 || line.LocationId <= 0)
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: select the item and its place.");
            }

            EnsureCountable(line.SortOrder, line.Counted);
            EnsureCountable(line.SortOrder, line.Packs);
            EnsureCountable(line.SortOrder, line.Loose);

            if (!lines.Any(other => SamePlace(other, line)))
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    private static bool SamePlace(CountSheetLine a, CountSheetLine b) =>
        a.ItemId == b.ItemId && a.LocationId == b.LocationId && string.Equals(a.Sublocation, b.Sublocation, StringComparison.OrdinalIgnoreCase);
}
