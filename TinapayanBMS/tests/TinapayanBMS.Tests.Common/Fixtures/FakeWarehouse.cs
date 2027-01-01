using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Mms;

namespace TinapayanBMS.Tests.Common.Fixtures;

/// <summary>
/// The warehouse as MMS Server keeps it, in memory: the stock a test gives it, the requisitions filed, each once under its id,
/// and what the test then does with them as the warehouse's people would (<see cref="Decide"/>, <see cref="Release"/>).
/// </summary>
public sealed class FakeWarehouse : IMmsWarehouse
{
    private readonly Dictionary<Guid, MmsRequisition> _filed = [];
    private int _releaseLine;

    public List<MmsStock> Stock { get; } = [];

    public List<MmsReturn> Returns { get; } = [];

    public IReadOnlyCollection<MmsRequisition> Filed => _filed.Values;

    public List<MmsRequest> Requests { get; } = [];

    /// <summary>What every call fails with, as when MMS Server's PC is off; null while it answers.</summary>
    public Exception? Trouble { get; set; }

    /// <summary>Whether the next requisition is filed but its answer lost on the way back.</summary>
    public bool LosesTheAnswer { get; set; }

    /// <summary>The day last asked about.</summary>
    public DateOnly? AskedFor { get; private set; }

    /// <summary>The requisition whose own share was last asked to be left out of what's promised.</summary>
    public Guid? AskedBesides { get; private set; }

    /// <summary>What a new requisition is refused with, as for a material the warehouse has no item for; null while it's taken.</summary>
    public string? RefusesRequests { get; set; }

    /// <summary>What a return is refused with, as when the warehouse has put the lot right itself; null while it's taken.</summary>
    public string? RefusesReturns { get; set; }

    public Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken) => Answer(() => new MmsStatus(MmsStatus.AppName, "1.0.99", "Production"));

    public Task<IReadOnlyList<MmsStock>> GetStockAsync(DateOnly inDateOn, Guid? besides, CancellationToken cancellationToken) => Answer<IReadOnlyList<MmsStock>>(() =>
    {
        (AskedFor, AskedBesides) = (inDateOn, besides);
        return [.. Stock];
    });

    public Task<MmsRequisition> FileAsync(Guid id, MmsRequest request, CancellationToken cancellationToken) => Answer(() =>
    {
        if (!_filed.TryGetValue(id, out var filed))
        {
            if (RefusesRequests is { } refusal)
            {
                throw new BusinessRuleException(refusal);
            }

            Requests.Add(request);
            filed = _filed[id] = new MmsRequisition(
                id, $"MRS-2026-{_filed.Count + 1:0000}", MmsRequisitionStatus.Submitted, null, null, null,
                [.. request.Lines.Select(l => new MmsRequisitionLine(l.RmsMaterialId, l.Name, l.Unit, l.Quantity, null, 0m))], []);
        }

        if (LosesTheAnswer)
        {
            LosesTheAnswer = false;
            throw new MmsUnavailableException("MMS Server did not answer in time. Try again.");
        }

        return filed;
    });

    public Task<MmsRequisition> GetAsync(Guid id, CancellationToken cancellationToken) => Answer(() => Find(id));

    public Task<MmsRequisition> CancelAsync(Guid id, string reason, CancellationToken cancellationToken) => Answer(() => Find(id).Status switch
    {
        MmsRequisitionStatus.Released or MmsRequisitionStatus.ClosedShort or MmsRequisitionStatus.Cancelled => Find(id),
        MmsRequisitionStatus.PartlyReleased => _filed[id] = Find(id) with { Status = MmsRequisitionStatus.ClosedShort, Reason = reason },
        _ => _filed[id] = Find(id) with { Status = MmsRequisitionStatus.Cancelled, Reason = reason },
    });

    /// <summary>The warehouse's records put back to a time before any of it was filed.</summary>
    public void Forget() => _filed.Clear();

    /// <summary>The warehouse closes what's left of it short.</summary>
    public void CloseShort(Guid id, string reason) => _filed[id] = Find(id) with { Status = MmsRequisitionStatus.ClosedShort, Reason = reason };

    public Task ReturnAsync(Guid id, MmsReturn missing, CancellationToken cancellationToken) => Answer(() =>
    {
        if (RefusesReturns is { } refusal)
        {
            throw new BusinessRuleException(refusal);
        }

        Returns.Add(missing);
        return true;
    });

    /// <summary>The warehouse approves it in full or cut to <paramref name="cutTo"/>, or rejects it saying why.</summary>
    public void Decide(Guid id, string? rejectedWhy = null, decimal? cutTo = null) => _filed[id] = Find(id) with
    {
        Status = rejectedWhy is null ? MmsRequisitionStatus.Approved : MmsRequisitionStatus.Rejected,
        Reason = rejectedWhy,
        DecidedBy = "Warehouse Officer",
        Lines = [.. Find(id).Lines.Select(l => l with { Approved = rejectedWhy is null ? cutTo ?? l.Asked : null })],
    };

    /// <summary>The warehouse releases a lot against it; <paramref name="isLast"/> when that's all of it.</summary>
    public void Release(Guid id, int materialId, string lot, DateOnly? expiry, decimal grams, bool isLast = true)
    {
        var found = Find(id);
        _filed[id] = found with
        {
            Status = isLast ? MmsRequisitionStatus.Released : MmsRequisitionStatus.PartlyReleased,
            Lines = [.. found.Lines.Select(l => l.RmsMaterialId == materialId ? l with { Released = l.Released + grams } : l)],
            Released = [.. found.Released, new MmsLot(++_releaseLine, "MIS-2026-0001", new DateOnly(2026, 12, 1), materialId, found.Lines.First(l => l.RmsMaterialId == materialId).Name, lot, expiry, "Warehouse", grams)],
        };
    }

    private MmsRequisition Find(Guid id) => _filed.TryGetValue(id, out var found) ? found : throw new BusinessRuleException("MMS has no requisition from this application under that id.");

    private Task<T> Answer<T>(Func<T> answer)
    {
        if (Trouble is { } trouble)
        {
            return Task.FromException<T>(trouble);
        }

        try
        {
            return Task.FromResult(answer());
        }
        catch (Exception refused)
        {
            return Task.FromException<T>(refused);
        }
    }
}
