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
/// A count sheet's line: an item at a place (docs/adr/0049), what was there as it was added, which is what its count is posted
/// against (docs/adr/0064), and what was counted, in its standard unit.
/// </summary>
/// <param name="UnitId">The unit it's counted in, as the line was added, with its factor (docs/adr/0060); null for the standard unit.</param>
/// <param name="Packs">How many of that unit were counted; with <paramref name="Loose"/>, what Counted is worked out from.</param>
/// <param name="Loose">What was in opened packs, in the standard unit.</param>
/// <param name="TypedInUnitId">The item's standard unit as the line was added; null for one saved before. Sent, not read.</param>
public sealed record CountSheetLineDetail(
    int ItemId, int LocationId, string Sublocation, decimal? Snapshot, decimal? Counted,
    int? UnitId = null, decimal? UomFactor = null, decimal? Packs = null, decimal? Loose = null, int? TypedInUnitId = null);

/// <summary>A count sheet as its form edits it.</summary>
/// <param name="CompletedAt">When it last posted to stock.</param>
/// <param name="CompletedOn">The day the count was finished, as typed; null for the day it's completed.</param>
/// <param name="Posted">What it has put into stock so far (docs/adr/0065); null before its first Complete. Read, not sent.</param>
public sealed record CountSheetDetail(
    int Id, string? Number, CountSheetStatus Status, DateOnly CountedOn, string? Remarks, string? CreatedBy, DateTime? StartedAt, string? CompletedBy,
    DateTime? CompletedAt, DateTime? UpdatedAt, IReadOnlyList<CountSheetLineDetail> Lines, DateOnly? CompletedOn = null,
    IReadOnlyList<CountPosted>? Posted = null);

/// <param name="SaveKey">A new one's own, the same each time it's sent (docs/adr/0054).</param>
public sealed record CountSheetSaveRequest(CountSheetDetail Sheet, DateTime? OpenedSavedAt, Guid? SaveKey = null);

/// <summary>A count sheet's Cancel or Reopen, of the version the form opened.</summary>
public sealed record CountSheetStep(int Id, DateTime? OpenedSavedAt);

/// <summary>The count sheets' reads, with Stock Control's View right.</summary>
public interface ICountSheetQueries
{
    Task<IReadOnlyList<CountSheetSummary>> ListAsync(CancellationToken cancellationToken);

    Task<CountSheetDetail> GetAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// A count sheet's steps: Save (numbered CS-YYYY-#### as it's made), Complete, which posts what was counted less what was there
/// as each line was added, and locks it, Reopen, which unlocks it (docs/adr/0065), and Cancel, all with Stock Control's Edit
/// right (docs/adr/0041).
/// </summary>
public interface ICountSheetEditor
{
    /// <summary>Saves its lines, and what's counted of them so far.</summary>
    Task<int> SaveAsync(CountSheetSaveRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Saves it and completes it: each counted line's difference from its snapshot goes into or out of stock, less what the sheet
    /// posted there before it was reopened.
    /// </summary>
    Task<int> CompleteAsync(CountSheetSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Unlocks a completed or cancelled one, to be counted again: its stock is as it is until the next Complete.</summary>
    Task ReopenAsync(CountSheetStep step, CancellationToken cancellationToken);

    /// <summary>Drops one still open, and puts back what it posted before it was reopened.</summary>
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
                l.ItemId, l.LocationId, l.Sublocation, l.Snapshot, l.Counted, l.UnitId, l.UomFactor, l.Packs, l.Loose))],
            s.CompletedOn ?? (s.CompletedAt is { } at ? DateOnly.FromDateTime(at) : null),
            s.CompletedAt is null ? null : await sheets.PostedAsync(id, cancellationToken));
    }
}

/// <inheritdoc cref="ICountSheetEditor"/>
internal sealed class CountSheetEditor(
    IUnitOfWork unitOfWork, ICountSheetRepository sheets, IItemRepository items, IFormNumberSource numbers, IStockPoster stock, ICurrentUser current,
    IChangeFeed changes, TimeProvider clock, SaveOnce once) : ICountSheetEditor
{
    public async Task<int> SaveAsync(CountSheetSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var id = await OnceAsync(CountSheetStatus.InProgress, request, async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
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
        IReadOnlyList<int> itemIds = [];
        var id = await OnceAsync(
            CountSheetStatus.Completed, request,
            async () =>
            {
                var sheet = await PrepareAsync(request, user.Id, cancellationToken);
                if (sheet.Lines.All(l => l.Counted is null))
                {
                    throw new BusinessRuleException("Type what was counted on at least one line.");
                }

                sheet.Status = CountSheetStatus.Completed;
                sheet.CompletedByUserId = user.Id;
                sheet.CompletedAt = clock.GetLocalNow().DateTime;
                if (sheet.CompletedOn is null)
                {
                    sheet.CompletedOn = Today;
                    StockControlRules.EnsureCompletedOn(sheet.CountedOn, Today, Today);
                }

                await sheets.SaveAsync(sheet, cancellationToken);
                itemIds = await PostAsync(sheet, sheet.Lines, user.Id, cancellationToken);
                return sheet.Id;
            },
            cancellationToken);
        Published(id, itemIds);
        return id;
    }

    // Brings stock up to what the lines say, over what the sheet posted before; the items whose stock moved. What comes in goes
    // first, as a transfer's does.
    private async Task<IReadOnlyList<int>> PostAsync(CountSheet sheet, IReadOnlyList<CountSheetLine> lines, int userId, CancellationToken cancellationToken)
    {
        var postings = StockControlRules.Postings(sheet, lines, await sheets.PostedAsync(sheet.Id, cancellationToken));
        await stock.PostAsync([.. postings.OrderBy(p => p.To is null)], userId, cancellationToken);
        return [.. postings.Select(p => p.ItemId).Distinct()];
    }

    private void Published(int id, IReadOnlyList<int> movedItems)
    {
        changes.Published(ChangeArea.StockControl, id);
        if (movedItems.Count > 0)
        {
            changes.Published(ChangeArea.Stock, 0);
            foreach (var itemId in movedItems)
            {
                changes.Published(ChangeArea.Items, itemId);
            }
        }
    }

    public async Task ReopenAsync(CountSheetStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        AccessRules.EnsureCanEdit(current.User, AccessArea.StockControl);
        await unitOfWork.RunAsync(
            async () =>
            {
                var sheet = await OpenedAsync(step, cancellationToken);
                if (!StockControlRules.CanReopen(sheet.Status))
                {
                    throw new BusinessRuleException($"{sheet.Number} is {Words(sheet.Status)}, not completed.");
                }

                // One cancelled before its count started (docs/adr/0064) has nothing expected on its lines yet: the form adds them anew.
                sheet.Status = sheet.StartedAt is null ? CountSheetStatus.Open : CountSheetStatus.InProgress;
                await sheets.SaveAsync(sheet, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, step.Id);
    }

    // The sheet, as the form opened it.
    private async Task<CountSheet> OpenedAsync(CountSheetStep step, CancellationToken cancellationToken)
    {
        var sheet = await sheets.FindAsync(step.Id, cancellationToken) ?? throw new BusinessRuleException(CountSheetQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(sheet.Number, sheet.UpdatedAt, step.OpenedSavedAt);
        return sheet;
    }

    public async Task CancelAsync(CountSheetStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var itemIds = await unitOfWork.RunAsync(
            async () =>
            {
                var sheet = await OpenedAsync(step, cancellationToken);
                if (StockControlRules.CanReopen(sheet.Status))
                {
                    throw new BusinessRuleException($"{sheet.Number} is {Words(sheet.Status)}, so it can't be cancelled.");
                }

                (sheet.Status, sheet.CompletedOn, sheet.CompletedAt, sheet.CompletedByUserId) = (CountSheetStatus.Cancelled, null, null, null);
                await sheets.SaveAsync(sheet, cancellationToken);
                return await PostAsync(sheet, [], user.Id, cancellationToken);
            },
            cancellationToken);
        Published(step.Id, itemIds);
    }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    internal static string Words(CountSheetStatus status) => status == CountSheetStatus.InProgress ? "in progress" : status.ToString().ToLowerInvariant();

    // The sheet as it's to be saved, being counted from its first save on: a new one numbered, one left open before docs/adr/0064
    // started now.
    private async Task<CountSheet> PrepareAsync(CountSheetSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var d = request.Sheet;
        CountSheet sheet;
        if (d.Id == 0)
        {
            var lines = await LinesAsync(d.Lines, [], cancellationToken);
            sheet = new CountSheet
            {
                Number = await numbers.TakeNumberAsync(FormNumbers.CountSheets, d.CountedOn.Year, cancellationToken), CreatedByUserId = userId, Lines = lines,
            };
        }
        else
        {
            sheet = await sheets.FindAsync(d.Id, cancellationToken) ?? throw new BusinessRuleException(CountSheetQueries.GoneText);
            if (StockControlRules.CanReopen(sheet.Status))
            {
                throw new BusinessRuleException($"{sheet.Number} is {Words(sheet.Status)}, so it doesn't change: reopen it first.");
            }

            SavedVersionRules.EnsureNotSavedSince(sheet.Number, sheet.UpdatedAt, request.OpenedSavedAt);
            sheet.Lines = await LinesAsync(d.Lines, sheet.Lines, cancellationToken);
        }

        sheet.Status = CountSheetStatus.InProgress;
        sheet.StartedAt ??= clock.GetLocalNow().DateTime;
        (sheet.CountedOn, sheet.CompletedOn) = (d.CountedOn, d.CompletedOn);
        if (sheet.CompletedOn is { } completedOn)
        {
            StockControlRules.EnsureCompletedOn(sheet.CountedOn, completedOn, Today);
        }

        sheet.Remarks = TextRules.Optional(d.Remarks, CountSheet.RemarksMaxLength, "the remarks");
        await sheets.SaveAsync(sheet, cancellationToken);
        return sheet;
    }

    // The lines as sent, each with what the form showed as expected and the unit it was counted in, so what's posted is the
    // difference that was shown.
    private async Task<List<CountSheetLine>> LinesAsync(
        IReadOnlyList<CountSheetLineDetail> sent, IReadOnlyList<CountSheetLine> saved, CancellationToken cancellationToken)
    {
        var known = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var lines = new List<CountSheetLine>();
        foreach (var l in sent)
        {
            var line = new CountSheetLine
            {
                SortOrder = lines.Count + 1, ItemId = l.ItemId, LocationId = l.LocationId, Sublocation = (l.Sublocation ?? string.Empty).Trim(),
                Snapshot = l.Snapshot, UnitId = l.UnitId, UomFactor = l.UomFactor,
            };
            if (line.ItemId <= 0 || line.LocationId <= 0 || line.Snapshot is null)
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: select the item and its place.");
            }

            var item = known.GetValueOrDefault(line.ItemId)
                ?? throw new BusinessRuleException($"Line {line.SortOrder}: that item isn't there any more. Remove the line.");
            if (lines.FirstOrDefault(other => SamePlace(other, line)) is { } first)
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: {item.Name} at that place is on line {first.SortOrder} already.");
            }

            EnsureUnits(line, item, l.TypedInUnitId, saved.FirstOrDefault(s => SamePlace(s, line)));
            Count(line, l);
            lines.Add(line);
        }

        return lines;
    }

    // A line's figures are in its item's units as it was added: refused once those are others (docs/adr/0044, 0060), unless they're
    // the saved line's, whose standard unit the sheet's saved version guards.
    private static void EnsureUnits(CountSheetLine line, Item item, int? typedIn, CountSheetLine? saved)
    {
        var now = ItemRules.CountingUnitOf(item);
        var isCountedSo = (line.UnitId, line.UomFactor) == (now?.UnitId, now?.Factor) || (saved is not null && (line.UnitId, line.UomFactor) == (saved.UnitId, saved.UomFactor));
        if (!isCountedSo || (typedIn is { } unit && unit != item.StandardUnitId))
        {
            throw new BusinessRuleException($"Line {line.SortOrder}: {item.Name}'s units were changed since the line was added. Remove it and add it again.");
        }
    }

    // What was counted: in the unit it's counted in, the packs and the loose sent, and what they come to.
    private static void Count(CountSheetLine line, CountSheetLineDetail sent)
    {
        if (line.UomFactor is { } factor)
        {
            (line.Packs, line.Loose) = (Rounded(sent.Packs), Rounded(sent.Loose));
            EnsureCountable(line.SortOrder, line.Packs);
            EnsureCountable(line.SortOrder, line.Loose);
            line.Counted = StockControlRules.CountedOf(line.Packs, line.Loose, factor);
        }
        else
        {
            line.Counted = Rounded(sent.Counted);
        }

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

    private static bool SamePlace(CountSheetLine a, CountSheetLine b) =>
        a.ItemId == b.ItemId && a.LocationId == b.LocationId && string.Equals(a.Sublocation, b.Sublocation, StringComparison.OrdinalIgnoreCase);
}
