namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// Settings → Orders: the cut-off time after which an order received the day before its date goes into the next production
/// cycle unless the Production Supervisor agrees (SOP-PRD-001, step 1). One row at most (Id 1); none means no cut-off.
/// </summary>
public sealed class OrderSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public TimeOnly? CutOffTime { get; set; }
}
