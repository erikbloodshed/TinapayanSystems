namespace TinapayanBMS.Domain.Enums;

/// <summary>
/// The two stores that hold the raw materials (SOP-PRD-001, section 1): primary storage, in several locations, run by the
/// Purchasing and Warehouse Officer; and the pre-weigh department, the Dry and Wet Storekeepers', which the kits are weighed
/// from.
/// </summary>
public enum StockStore
{
    Primary,
    PreWeigh,
}
