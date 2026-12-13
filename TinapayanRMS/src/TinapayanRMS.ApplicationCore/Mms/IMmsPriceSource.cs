namespace TinapayanRMS.ApplicationCore.Mms;

/// <summary>
/// TinapayanMMS's price list, read from MMS Server with this PC's key (docs/adr/0029). What can't be read is a
/// <see cref="MmsUnavailableException"/> saying why.
/// </summary>
public interface IMmsPriceSource
{
    /// <summary>Whether this PC is connected to MMS at all: with no address, nothing of it shows.</summary>
    bool IsOn { get; }

    Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Every item in use, by name, with its suppliers' prices.</summary>
    Task<IReadOnlyList<MmsItem>> GetItemsAsync(CancellationToken cancellationToken);
}
