using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// A line's item list, as inFlow's: what it tells of each item (its category, what's on hand and on order, its last price),
/// and an item added from it.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    /// <summary>Asks an item's name, starting with what was typed, and its standard unit; null when the user thinks better of it.</summary>
    public Interaction<string, NewOrderItem?> PromptForNewItem { get; } = new();

    /// <summary>A line's list can add an item: for someone with Items' Edit right.</summary>
    public bool CanAddItem => CanEditOrder && _user.CanEdit(AccessArea.Items);

    /// <summary>The list can open an item on the Items screen: for someone with Items' View right.</summary>
    public bool CanViewItems => _user.CanView(AccessArea.Items);

    /// <summary>What's known of an item besides its name; none from a server from before it was told.</summary>
    public ItemFigures? FiguresOf(ReceivingItemChoice item) => _view.Figures.GetValueOrDefault(item.Id);

    /// <summary>The unit an item's stock is counted in.</summary>
    public string StandardUnitOf(ReceivingItemChoice item) => Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty;

    /// <summary>The unit a new line of the item starts in: its purchasing unit, else its standard one.</summary>
    public UnitOfMeasureDetail? OrderUnitOf(ReceivingItemChoice item) => Choices.Units.FirstOrDefault(u => u.Id == (item.PurchasingUnitId ?? item.StandardUnitId));

    /// <summary>The price a new line of the item starts at, per its <see cref="OrderUnitOf"/>.</summary>
    public decimal? LastPriceOf(ReceivingItemChoice item) => PriceFor(item, OrderUnitOf(item));

    /// <summary>
    /// Adds an item from a line's list, asking for it (<see cref="PromptForNewItem"/>), and picks it on the line. A name
    /// that's listed after all is picked instead, and one out of use is pointed to rather than added again.
    /// </summary>
    public async Task AddItemAsync(PurchaseOrderLineRow row, string typed)
    {
        var (order, isLine) = (EditingId, Lines.Contains(row));
        if (!CanAddItem || await PromptForNewItem.Handle(typed) is not { } answer)
        {
            return;
        }

        var asked = answer with { Name = answer.Name.Trim() };
        if (Choices.Items.FirstOrDefault(i => string.Equals(i.Name, asked.Name, StringComparison.OrdinalIgnoreCase)) is { } listed)
        {
            if (listed.IsActive)
            {
                PutOnLine(listed);
            }
            else
            {
                ErrorMessage = $"{listed.Name} is out of use. Tick Active on it on the Items screen to order it again.";
            }

            return;
        }

        ReceivingItemChoice? added = null;
        await RunSafelyAsync(async () => added = await _view.AddItemAsync(asked));
        if (added is { } item)
        {
            if (PutOnLine(item))
            {
                SuccessMessage = $"{item.Name} was added. Its category, purchasing unit and reorder point are on the Items screen.";
            }
        }

        // The line may have been read again while the item was asked for (the order saved on another PC): the same line as it
        // is now, by its id. The table's add row is no line yet, and stays as it is.
        bool PutOnLine(ReceivingItemChoice item)
        {
            var line = !isLine || Lines.Contains(row) ? row : Lines.FirstOrDefault(l => l.LineId != 0 && l.LineId == row.LineId);
            if (line is null || EditingId != order || !CanEditOrder || HasCome(line))
            {
                ErrorMessage = $"{item.Name} is on the Items screen, but not on this order, which was changed meanwhile. Pick it on a line.";
                return false;
            }

            AsUndoStep(() => line.Item = item);
            return true;
        }
    }
}
