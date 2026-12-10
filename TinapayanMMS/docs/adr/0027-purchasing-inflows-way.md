# 0027. Purchase orders inFlow's way: discount and VAT, receiving and returns on the order

**Status:** Accepted, 2026-12-10, the owner: "refactor the way purchase order is created and the stocks receive. copy
some of the features of tinapayanhub for this", with inFlow's *create and complete a purchase order* as the reference,
"we only transfer stocks to department and sell it". The owner's answers, each asked: a Receive tab on the order; keep
approval; prices, discount and tax (if taxable), no freight or payments; the supplier decides whether a line is taxable,
a line can be changed; one rate, prices without it; a discount per line, a percentage or an amount off each unit; a
Return tab on the order. Amends ADR 0021, 0024 and 0025 where they say otherwise.

## Context

A purchase order (ADR 0024) only ordered. Its goods came in on a separate form: Receiving, a new receipt, the order
picked, Fill from Order. What went back to the supplier was another form, tied to nothing, its lots any supplier's.
TinapayanHub and inFlow keep the whole of a purchase on the order: the lines with their discounts and taxes, a Receive
tab filled with what's left and received in parts, a return taken from what came. The shop's suppliers give discounts
per line and charge VAT, or don't when they aren't registered for it, and MMS's order carried neither. MMS has no sales
side: stock leaves the warehouse only by releases to the departments.

## Decision

- **An order line has a discount and says whether it's taxed.** The discount is a percentage or an amount off each unit
  (TinapayanHub's `OrderRules.LineSubTotal`). A new line is taxed when the order's supplier is VAT-registered (a tick
  on the supplier); the line's own tick can be changed while the lines can.
- **One VAT rate, in Settings → Stores, 12% to start; prices are without it.** An order shows Subtotal (each line's
  quantity × price), Discount, VAT (the rate on the taxed lines' amounts after discount, rounded once) and Total. Every
  figure is to the centavo, half away from zero (`PurchaseOrderTotals`). The rate is copied onto the order while its
  lines can change, so an order once submitted keeps the rate it was approved at.
- **The price check is per line, on the price after discount.** Approving keeps each line's net price; a price or a
  discount confirmed afterwards that puts a line's net above it sends the order back for approval. A lower one doesn't.
- **An item may be on several lines** (a free line at 100% off, the same item at two prices).
- **An order names where it's received into** (a location, the user's own to start with) and the supplier's reference.
- **The order has Order, Receive and Return tabs.** The Receive tab is the order's draft receipt (RR) and the Return tab
  its draft return (RTV): each line names an order line (a receipt's) or a lot it received (a return's). **Auto Fill**
  puts in what's left; **Receive** posts the draft, numbered then, and the tab starts empty again, so an order is
  received in parts as often as it's delivered. Receiving and returning need Receiving's Edit right.
- **Nothing comes in beyond what's left on a line.** More than was ordered is a delivery with no order, on Receiving.
- **A return doesn't reopen the order.** The line counts what went back; what's still to come and the order's step stay.
- **Receiving and Returns to Supplier keep what has no order**: a delivery with no purchase order, and a return of stock
  that came without one.
- **Placing an order keeps each item's price before discount** in the supplier's catalog. A discount is a deal, not the
  supplier's price.

## Consequences

- A purchase is one form from order to delivery to return, as in TinapayanHub; every movement still names its RR or RTV.
- The approved total counts discounts and VAT, and a discount taken away after approval is caught.
- Two receipts against one order at once no longer overwrite each other's count: the order's row is locked first.
- A database from before has orders with no VAT and no discount, and their totals stay as they were. An existing
  Settings → Stores row reads 0% VAT until it's set.
- The app and MMS Server must be the same version: the order's records change on the wire.

## Amended 2026-12-10: an administrator deletes an order nothing has come against

The owner: "Approve purchase order can be deleted by the administrator account". Asked how far that goes, they chose
any order not yet received. A numbered order used to be kept whatever happened to it, so it could only be cancelled.
Now an **administrator** can delete one at any step (Submitted, Declined, Approved, Placed, Closed Short, Cancelled)
while **no receipt has been posted against it**. A posted receipt keeps it, even one whose lines were all rejected:
a posted form never changes (ADR 0024), and the order it names stays with it. A return needs something received, so an
order that can go has no return.
- **The Receive tab's draft goes with it**, first, since its lines point at the order's.
- **The order's row is locked first**, as receiving on it does, so a Receive posting on another PC finishes before the
  check or finds the order gone. Delete sends the order as it was opened (a step, `POST /purchase-orders/delete`), and
  one saved since is refused, as every other step is: a buyer may have placed it meanwhile.
- **The refusal says what's left to do**: close it short or cancel it while it's placed and nothing was accepted, close
  it short once something was, nothing once it's closed.
- **Its number isn't used again**: the series keeps counting, and the list shows the gap.
- Everyone else still deletes only a draft never submitted.

## Rejected

- **Receiving on Receiving, started from the order.** Two forms for one purchase, the one the owner asked to change.
- **A table of pending receive lines on the order.** It would repeat the receipt line's lot, expiry, place,
  temperature and rejection, and need a link to the RR that posted it.
- **Receiving more than ordered, with a confirmation.** The approval is of what's bought; more comes on a receipt with no
  order, where it's plain to see.
- **A return reopening the order.** The returned quantity would count as on order for Reorder Stock while nothing is
  coming, and a received or closed order would change step after its approval.
- **Freight, payments and a Paid step**, as inFlow has. Paying suppliers is accounting's, and stock is counted, not
  valued (ADR 0025).
- **Tax decided by the item, or ticked on every line.** Whether VAT is charged is the supplier's registration; an exempt
  item is the line's exception.
- **Prices that include VAT.** The owner's choice: prices without it, the tax added.
