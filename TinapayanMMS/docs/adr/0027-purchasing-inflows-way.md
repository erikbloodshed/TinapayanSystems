# 0027. Purchase orders inFlow's way: discount and VAT, receiving and returns on the order

**The Receive and Return tabs are no longer drafts posted into numbered RRs and RTVs:** ADR 0045, 2026-12-18, makes them
lines on the order that Save settles with stock. What this record says about the order itself, its discounts, its tax and
what the tabs hold still holds.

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
tab filled with what's left and received in parts, a return taken from what came. The business's suppliers give discounts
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
  (Reversed 2026-12-15, below: it comes in on its line, after a warning.)
- **A return doesn't reopen the order** (only Reopen does, amended below). The line counts what went back; what's still to come and the order's step stay.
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

## Amended 2026-12-15: Complete Order, one Completed step, and Reopen

The owner, again with inFlow's *create and complete a purchase order*: "Inflow has this capability to mark a purchase
order as complete". Asked, they chose one Complete button for Close Short, Received and Closed Short becoming one
Completed step, and reopening a completed order by anyone with Purchase Orders' Edit right.
- **Complete Order** takes the place of Close Short, on a placed or partly received order. While some of a line is still
  to come it asks why, as Close Short did; with nothing to come it only asks first. Its Receive tab's draft goes, as
  before.
- **One step to the user, Completed**: the list's folder, the order's Step tile and Purchase Order Status say Completed
  whether everything came or not; the list says how much came of one completed short ("· 75% received"). An order still
  completes by itself as its last goods are received. The database keeps the two values it had, `Received` (everything
  came) and `ClosedShort` (completed with some still to come, and why), so no row changes and an order still tells
  which it was. The list's folders are Open, Completed and Cancelled where Open, Received and Closed were.
- **Reopen** (Edit) takes a completed order back to Partly Received, or to Placed when nothing came, and drops why it
  was completed short. What's still to come counts as on order again for Reorder Stock. A reopened order completes
  again by itself, as its last goods are received, or by Complete Order.
- The steps' endpoints are `/purchase-orders/complete` and `/reopen`. `/close-short` stays, as Complete Order, for an
  app from before that's still sending it.

## Amended 2026-12-15: more than was ordered comes in on its line, after a warning

The owner, of inFlow receiving more than was ordered: asked, they chose to allow it after a warning, on the same order
line, over keeping the refusal or adding an unexpected line.
- **Receive warns, then takes it**: its question starts with what's over, each in its order line's unit ("More than was
  ordered: 1 sk of Flour (line 1).") and, answered yes, the receipt is posted. MMS Server no longer refuses it.
  What's within rounding of what's to come (11 pcs as 3.6667 packs of 3) is still all of it, and no warning.
- **The extra counts on its line**: received can be above ordered ("5 of 4"), priced at the line's price after
  discount; the order completes; how much has come stays at most 100%, and nothing is still to come or on order.
- The approval is still of what was ordered: the warning is where the extra is seen, and the RR keeps it.

## Amended 2026-12-15: everything purchased goes through a purchase order

The owner, of inFlow doing everything on the order: asked, they chose to remove the Receiving and Returns to Supplier
screens, over keeping them for what comes or goes back with no order.
- **Goods come in only on an order's Receive tab and go back only on its Return tab.** What's purchased without one (at the
  market, say) needs an order made, approved and placed first. MMS Server's `/api/v1/receipts` and
  `/api/v1/supplier-returns`, and their use cases, are gone; `ReceiptPosting` is what the Receive tab posts with.
- **Every order shows its Order, Receive and Return tabs**, a new draft's too, as inFlow's do: before the order is
  placed, Receive and Return say what has to happen first (submit, approval, Place), so the tabs are seen from the start.
- **An RR's or RTV's number on its tab previews its slip**, printed from the order's Received or Returned table (with the
  receipt's reference, each line's temperature, and the return's reason). Quick Find and the Stock Card open an RR or
  RTV with its order.
- **A lot that came with no order can't go back to the supplier**: opening stock, an adjustment, or an RR from before.
  It's written off by an adjustment or wastage instead. An RR or RTV from before with no order stays in the tables and
  on the Stock Card (its number not a link), and out of Quick Find; the business's database had none.
- The Receiving right stays: it's the Receive and Return tabs' Edit, and as before it goes with Purchase Orders' View,
  without which a storekeeper sees no order to receive on.
- A draft RR or RTV from before with no order is left in its table, with no screen to post or delete it; nor does an
  app from before find Receiving on the server any more (it gets an error there) or warn of what's over on Receive.
  The business's database had neither, and every PC is updated with the server.

## Rejected

- **Receiving on Receiving, started from the order.** Two forms for one purchase, the one the owner asked to change.
- **Keeping Receiving and Returns to Supplier for what comes with no order.** Two ways to receive, and a purchase that
  skips its approval; the owner chose one way.
- **A table of pending receive lines on the order.** It would repeat the receipt line's lot, expiry, place,
  temperature and rejection, and need a link to the RR that posted it.
- **Receiving more than ordered, with a confirmation.** The approval is of what's purchased; more comes on a receipt with no
  order, where it's plain to see. (Taken up 2026-12-15, at the owner's word: see above.)
- **A return reopening the order.** The returned quantity would count as on order for Reorder Stock while nothing is
  coming, and a received or closed order would change step after its approval.
- **Freight, payments and a Paid step**, as inFlow has. Paying suppliers is accounting's, and stock is counted, not
  valued (ADR 0025).
- **Tax decided by the item, or ticked on every line.** Whether VAT is charged is the supplier's registration; an exempt
  item is the line's exception.
- **Prices that include VAT.** The owner's choice: prices without it, the tax added.

## Amended 2026-12-15: Reopen undoes what came

The owner, finding that a reopened order still showed what had been received: Reopen undoes the receipts. It voids every
RR and RTV of the order (ADR 0024, amended): what went back comes back into stock, then what came goes out, and the order
is Placed again with its lines' received and returned at 0, its Receive and Return lines typed but not posted let go of.
It's refused, changing nothing, once some of what came has been used or moved since, naming the lot. The Receive and
Return tabs list a voided slip muted, "voided"; nothing counts it. An order with a voided RR is kept, as one with a posted
one is: an administrator can't delete it. Reopen takes Receiving's Edit right as well as Purchase Orders', since it undoes
what posting receipts and returns takes. An order saved as a draft before orders were numbered on their first save reads as
open with no number: its Save is ready untouched, and numbers it.

## Superseded in part 2026-12-15: no Submit, Approve or Place

ADR 0041: an order is numbered and open at its first save, and its lines change until a receipt is posted against it. What
this record says of Submit, Approve, Decline, Place, the price confirmed above the one approved, and the rate kept from Submit
no longer holds; the rest does.

## Amended 2026-12-15: receiving and returning on the order's own lines

The owner found the Receive tab's grid a second layout to learn: its own columns, the order line picked again on each row.
Receiving is now on the order's lines, as inFlow's is. Each line has **Receive**, **Reject** and **Return** buttons; each
puts a line to fill in in a box under it (LineGrid's `Detail`, a Shared control's), filled in from the order line: what's
still to come of it less what's already under it, the order's place, the item's suggested expiry; or, for Return, the
first of its lots that can still go back, all of it. **Receive All** puts one under every line still to come.

One delivery is still one RR and one return one RTV: the boxes only collect lines, and **Post Receipt** and **Post
Return**, in bars under the lines while anything waits, post every box's at once, with the day and the supplier's DR or
the reason. The draft each order keeps on the server is the same one, so nothing changed under the screen. The Receive
and Return tabs now only list what was posted, receipt by receipt and return by return, with their slips to print.

A line taken off the order, or changed to another item, lets go of what was under it to receive when the order is saved,
as the server's draft would refuse it.
Until then, a line to receive or send back that's under no line of the order (its line taken away, its lot cleared or
no longer one that can go back, a draft from before that named no line) shows in a box under the table, to pick again or
take away: it still counts toward Post Receipt and Post Return, so it's never out of sight. Where the order takes no more,
or the user hasn't Receiving's Edit right, the boxes are read-only.


## Amended 2026-12-15: an order is completed, not completed by itself; a tab's rows posted one at a time

The owner pointed again at inFlow's manual (*Purchase orders*, pages 109–128): each row of its Receive tab has its own
button that posts that row at once, and once the last row brings everything in, inFlow asks whether to complete the order.
Asked, they chose a row's Receive posting that row alone, the question to complete, and a **Receive Everything** on the
Order tab that brings in all that's still to come and completes the order.
- **Only Complete Order completes an order**, or Receive Everything. One everything has come against stays open
  (Partly Received) and reads **All received** on the order, in the list ("· 100% received") and in Purchase Order Status,
  until it's completed; more can still come on it, after the warning. An order stored as Received stays completed. This
  replaces "completes by itself as its last goods are received" in the amendments above.
- **Receive and Return post the rows they name** (`PurchaseOrderStockRequest.Posting`, indexes into the tab's lines as
  typed; all of them when there are none). The tab's whole draft is saved and checked as before. The rows not posted move
  to a new draft, so the posted one keeps the draft's row and an order's RRs and RTVs keep the order they were posted in.
  The rows posted are checked again on their own, so one typed in a unit that doesn't divide what's still to come brings in
  all of it. An index that isn't a row is refused.
- **`PurchaseOrderStockRequest.Completes`**: once Receive has posted, an order nothing of which is still to come is
  completed in the same transaction, as Complete Order completes it, and what's left typed on the tab is let go of. It
  takes Purchase Orders' Edit right as well as Receiving's. With something still to come the order stays open.

## Amended 2026-12-15: the Receive and Return tabs, a row at a time

Supersedes "receiving and returning on the order's own lines" above. The owner pointed again at inFlow's manual (its
Receive tab, page 119): receiving isn't on the order's lines but on the Receive tab, each row a lot that came, with its
own Receive Date and a Received button that posts it. Asked, they chose a row's Receive posting that row at once, the
Return tab working the same way, and Receive Everything on the Order tab.
- **The Receive tab is one table** (LineGrid with its `Leading` rows, a Shared control's, in place of the box under a
  line): the rows received on top, read-only, each with a ✓ (a ✕ when it was turned away) and its RR, which prints its
  slip, listed by the day each came; the rows waiting under them, typed straight into: the order line it brings in,
  quantity, unit, lot, expiry, place, °C, and the day it came (inFlow's Receive Date: the row above's, or today). A
  row's **Receive** posts it alone as an RR dated its day (`PurchaseOrderStockRequest.Posting`); its **Reject** asks why
  and posts it turned away. When a row brings in the last of the order, Receive asks whether to complete it. **Auto
  Fill** adds a row for each order line with some still to come; the **Supplier's DR** under the rows goes on each RR
  posted. **Complete Order** sits under the rows, as inFlow's Complete does.
- **The Return tab is the same**: each row a lot at a place, how much, the day it goes back and why (the row above's to
  start with), and its **Return** posting it alone as an RTV on that day for that reason. **Auto Fill** adds a row for
  each lot with all of it that can go back, never more of a receipt line than is left of it.
- **Receive Everything**, on the Order tab, brings in all that's still to come, as ordered, into the order's place,
  today, as one RR, and completes the order (`Completes`), after asking. It waits while rows are typed on the Receive
  tab, whose rows have their own days.
- **Each row's day and reason are kept** with its tab's draft: `receipt_lines.received_on` and
  `supplier_return_lines.returned_on` and `reason`, nullable (a migration), so a row waiting keeps its own when another is
  posted or the order is saved. An RR is dated its rows' day when they say one, an RTV goes on its rows' day for their
  reason, else the tab's, and their lines then say the same; a line from before rows had their own takes its form's.
- **Each row posts on its own.** A row's Receive or Return sends the tab's other rows typed in full with it, kept as the
  draft; a row only half typed (no order line, quantity or place, or an expiring item's expiry) can't be kept on the
  server, so it stays on the form, unsaved, in its place, and doesn't stop the post. A row's own buttons wait until it's
  typed in full. A row with no reason isn't given another's: the draft says none of its own.
- **Completing is asked** only when the row brings in the last of the order, no other row waits on the Receive tab (Complete
  Order lets go of them) and nothing typed is unsaved.
- The order's lines lose their Receive, Reject and Return buttons, the boxes under them and the post bars; LineGrid's
  `Detail`, `ShowsDetail` and `DetailColumns` are gone.

## Amended 2026-12-15: the window laid out as inFlow's

The owner, asked, chose the purchase order's window to look like inFlow's (*Purchase orders*, pages 109–124), not only
work like it.
- **The header** keeps its buttons on top (Print, Copy, Save, Undo, Redo, Revert, Delete) and the order's details under
  them: the supplier, the day expected, where it's received into and the supplier's reference on the left; on the right
  **Order #**, **Date** (the day ordered), **Status** and who raised it, in place of the coloured figure tiles. The reason
  it was completed short or cancelled stays under them.
- **The Order tab's foot** has its remarks and, beside them on the right, its Subtotal, Discount, VAT and Total; then its
  buttons: Remove, Receive Everything, and Cancel Order, or Reopen once it's completed, moved there from the top as inFlow
  has them. Complete Order is under the Receive tab's rows.
- **Each tab has a light**, as inFlow's (`TabHeader`'s icon, `PurchaseOrderForm`'s `OrderLight`, `ReceiveLight` and
  `ReturnLight`): the Order tab green once anything's ordered, else red; Receive green once the order's completed, yellow
  while anything has come or rows wait, else red; Return yellow while rows wait, green once something has gone back and
  none wait, else red. What a reopening voided doesn't count.

## Superseded in part 2026-12-16: taxing schemes

ADR 0042: a line no longer says whether it's taxed, and the one VAT rate in Settings is gone. The order picks a taxing
scheme under its lines, the supplier's to start with, and its rate taxes every line; a supplier names its scheme in place
of VAT Registered. What this record says of a line's VAT, the supplier deciding it, the rate in Settings → Stores and an
exempt item as a line's exception no longer holds; the order still keeps the rate it was saved at once goods come.

## Amended 2026-12-16: the Purchase tab, and Receive without its percentage

The owner: the tabs at the foot of a purchase order are "Purchase (order shall be renamed to this), Receive (remove the
percentage), Return". The Order tab is now **Purchase**; the Receive tab's caption is only **Receive**, how much of the
order has come staying under its rows ("Received 40% of the order").

inFlow's order has a fourth tab, Unstock, where what the Return tab only records takes the goods out of stock. Asked,
the owner chose to leave it out: "it is redundant because there is a return tab already". A row's Return still posts
its RTV and takes the goods out of stock at once.

## Amended 2026-12-21: no place or supplier's reference on the order

The owner: "the Receive into field and Supplier's Ref Field is redudant since in the Receive tab the user can enter the
Location as well as the suppliers Ref which is the SI/DR". The order's header and its slip have neither now: where goods
go and the supplier's number (the column is **Supplier's SI/DR**) are each received row's. A row starts at its item's
default location while that's active, else the user's, else the business's, where it started at the order's. The order's `LocationId` and
`SupplierReference` columns stay, with what was saved in them, sent back as they were on a save; a new order leaves both
empty.
