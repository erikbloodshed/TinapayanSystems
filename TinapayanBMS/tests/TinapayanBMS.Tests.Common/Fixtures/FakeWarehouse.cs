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

    public Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken) => Answer(() => new MmsStatus(MmsStatus.AppName, "1.0.99", "Production"));

    public Task<IReadOnlyList<MmsStock>> GetStockAsync(DateOnly inDateOn, CancellationToken cancellationToken) => Answer<IReadOnlyList<MmsStock>>(() =>
    {
        AskedFor = inDateOn;
        return [.. Stock];
    });

    public Task<MmsRequisition> FileAsync(Guid id, MmsRequest request, CancellationToken cancellationToken) => Answer(() =>
    {
        if (!_filed.TryGetValue(id, out var filed))
        {
            Requests.Add(request);
            filed = _filed[id] = new MmsRequisition(
                id, $"MRS-2026-{_filed.Count + 1:0000}", MmsRequisitionStatus.Submitted, null, null, null,
                [.. request.Lines.Select(l => new MmsRequisitionLine(l.RmsMaterialId, l.Name, l.Unit, l.Quantity, null, 0m))], []);
        }

        if (LosesTheAnswer)
        {
            LosesTheAnswer = false;
            throw new MmsUnavailableException("MMS Server didn't answer in time. Try again.");
        }

        return filed;
    });

    public Task<MmsRequisition> GetAsync(Guid id, CancellationToken cancellationToken) => Answer(() => Find(id));

    public Task<MmsRequisition> CancelAsync(Guid id, string reason, CancellationToken cancellationToken) => Answer(() =>
        Find(id).Released.Count == 0
            ? _filed[id] = Find(id) with { Status = MmsRequisitionStatus.Cancelled, Reason = reason }
            : throw new BusinessRuleException($"Materials have been released against {Find(id).Number}: close it short instead."));

    public Task ReturnAsync(Guid id, MmsReturn missing, CancellationToken cancellationToken) => Answer(() =>
    {
        Returns.Add(missing);
        return true;
    });

    /// <summary>The warehouse approves it in full, or rejects it saying why.</summary>
    public void Decide(Guid id, string? rejectedWhy = null) => _filed[id] = Find(id) with
    {
        Status = rejectedWhy is null ? MmsRequisitionStatus.Approved : MmsRequisitionStatus.Rejected,
        Reason = rejectedWhy,
        DecidedBy = "Warehouse Officer",
        Lines = [.. Find(id).Lines.Select(l => l with { Approved = rejectedWhy is null ? l.Asked : null })],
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

    private MmsRequisition Find(Guid id) => _filed.TryGetValue(id, out var found) ? found : throw new BusinessRuleException("MMS has no requisition from this app under that id.");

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
