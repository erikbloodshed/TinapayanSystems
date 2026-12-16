using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// A tab's light, as inFlow's (its manual, pages 116–124): red while there's nothing on it, yellow while it's under way,
/// green when it's done.
/// </summary>
public enum TabLight
{
    Red,
    Yellow,
    Green,
}

/// <summary>The lights on the order's tabs (docs/adr/0027): how far each has got, at a glance.</summary>
public sealed partial class PurchaseOrderForm
{
    /// <summary>The Purchase tab's: green once anything's ordered, else red.</summary>
    public TabLight OrderLight => Lines.Any(l => !l.IsBlank) ? TabLight.Green : TabLight.Red;

    /// <summary>
    /// The Receive tab's: green once the order's completed, yellow while anything has come or rows wait, else red. What a
    /// reopening voided doesn't count.
    /// </summary>
    public TabLight ReceiveLight =>
        PurchaseOrderRules.IsCompleted(Status) ? TabLight.Green
        : _received.Any(l => !l.IsVoided) || ReceiveLines.Any(l => !l.IsBlank) ? TabLight.Yellow
        : TabLight.Red;

    /// <summary>
    /// The Return tab's: yellow while rows wait to go back, green once something has gone back and none wait, else red.
    /// What a reopening voided doesn't count.
    /// </summary>
    public TabLight ReturnLight =>
        ReturnLines.Any(l => !l.IsBlank) ? TabLight.Yellow
        : _returned.Any(l => !l.IsVoided) ? TabLight.Green
        : TabLight.Red;
}
