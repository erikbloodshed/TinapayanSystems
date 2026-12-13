namespace TinapayanBMS.ApplicationCore.Mms;

/// <summary>
/// The warehouse, as TinapayanMMS's server keeps it (its docs/adr/0038): what it has, and production's requisitions of it. A
/// call that can't reach it throws MmsUnavailableException; one it refuses throws a BusinessRuleException in MMS's own words.
/// Each form is sent under an id made here, so sending it again after a lost answer files nothing more.
/// </summary>
public interface IMmsWarehouse
{
    /// <summary>
    /// What answered, which must be MMS Server, with a certificate this PC trusts: another throws
    /// <see cref="UntrustedMmsException"/> with its fingerprint.
    /// </summary>
    Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>The warehouse's stock of each material it has an item for, in date on <paramref name="inDateOn"/>, and what's promised of it but to <paramref name="besides"/>, a requisition of ours.</summary>
    Task<IReadOnlyList<MmsStock>> GetStockAsync(DateOnly inDateOn, Guid? besides, CancellationToken cancellationToken);

    Task<MmsRequisition> FileAsync(Guid id, MmsRequest request, CancellationToken cancellationToken);

    Task<MmsRequisition> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Cancels one nothing has been released against.</summary>
    Task<MmsRequisition> CancelAsync(Guid id, string reason, CancellationToken cancellationToken);

    Task ReturnAsync(Guid id, MmsReturn missing, CancellationToken cancellationToken);
}
