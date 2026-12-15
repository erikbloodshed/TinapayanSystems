# TinapayanMMS User Manual

TinapayanMMS keeps the warehouse's raw materials: what comes in from suppliers, what production asks for, what's
released to it and what comes back, and what's on each shelf, by lot and expiry. This manual explains each screen and
how to do the everyday jobs. It doesn't assume any technical knowledge.

## 1. Key ideas

- **Items** are the materials the warehouse keeps: flour, sugar, butter, eggs, packaging. Each has a code and a name.
- **Units.** Every item is counted in one unit, its **standard unit** (for flour, kg). It may also be bought in a
  **purchasing unit** (a sack, which is 25 kg) and issued in an **issuing unit**. You can type a quantity in any of an
  item's units; the app turns it into the standard unit for you, and keeps what you typed.
- **Locations** are where stock is kept (the Warehouse, the Chiller, the Freezer), and **sublocations** the shelf or
  bin within one.
- **Departments** ask the warehouse for stock: production, the store, the kitchen, packaging, utilities. Each
  requisition names the department asking, and the releases and returns keep it.
- **Lots.** Every delivery's material is kept as a lot, with its expiry date. Materials are released earliest expiry
  first, and nothing past its date is ever released.
- **Forms.** Everything that moves stock is a numbered form: a receipt (RR), a release (MIS), a return (RTS), a wastage
  report (WR), an adjustment (ADJ), a count sheet (CS), a transfer (ST). A form you've posted can't be changed; a
  mistake is put right by another form.
- **Approvals.** A purchase order, a requisition, an adjustment and a wastage report wait for someone with the right to
  approve them, and nobody can approve their own. When something waits for you, the title bar shows how many beside a
  clipboard: click it to go there.
- **Signing in.** Everyone has their own user name and password. What you can see and do depends on the rights your
  administrator gave you.
- **Numbers** always use a dot for decimals and a comma for thousands, whatever Windows' region setting.

## 2. Signing in

TinapayanMMS works through **MMS Server**, which runs on the office PC that keeps the data. Every PC's app connects to
it, so everyone sees the same stock.

- **The first time a PC connects**, it may show the server's **fingerprint**: a long line of letters and numbers. Ask
  your administrator to compare it with the one written down when the server was set up. Only if they're the same, click
  **They're the Same: Trust It**. If the app says the certificate *has changed*, don't trust it: call your administrator.
- **The very first time anyone uses MMS**, it asks for the first administrator's account: a **User Name**, a **Full
  Name** and a **Password** typed twice. That person then adds everyone else in Settings → **Users**.
- **Every other time**, type your own **User Name** and **Password**, then **Sign In**. A password has at least 8
  characters.
- **The window locks itself** after a while without use (15 minutes unless your administrator changed it), and when you
  click the padlock in the title bar. Type your password to go on where you left off. **Sign In as Someone Else** signs
  you out, for another person to sign in at this PC: anything you left unsaved is lost.
- **Closing the app signs you out.** You're signed in once on each PC: if the app couldn't sign out as it closed (MMS
  Server out of reach, or the PC switched off), signing in again on that PC ends the old sign-in.
- **If the app says it can't reach MMS Server**, the office PC may be off or the network down. Click **Try Again** once
  it's back.
- **Changes show by themselves.** What someone saves on another PC appears on yours without refreshing: a list updates
  as you look at it. A form you're typing into keeps what you typed; if the record was changed meanwhile, its **Save**
  says so, and you open it again to see what was saved.
- **What you see depends on your rights.** A screen you have no right to see isn't on the bar down the left.
- **Find** (the magnifier in the title bar, or **Ctrl+K** anywhere): type part of an item's or supplier's name, or of a
  form's number (RR-2026, MRS-0012), and press **Enter** to open the best match on its own screen. Up and Down pick
  another. A release (MIS) opens with its requisition.
- **Print**: every form has a printer button beside its Save. It shows the form's slip as it is on the screen now, with
  lines to sign at the foot; a form not yet numbered is marked as a draft. A count sheet prints **blind, for counting**
  (without what the system holds) or **with expected quantities**. Each report's **Print** prints its table as you have
  it sorted and filtered. In the preview, **Print** opens Windows' print dialog, and **Export to PDF** saves a PDF.

## 3. Settings

Click the gear at the bottom of the bar down the left. Its pages are listed down its left in five groups, the same ones in
TinapayanRMS and TinapayanSMS:

| Group | Pages |
|---|---|
| **Shop** | Stock and Purchasing, Printing |
| **Lists** | Categories, Departments, Locations, Units of Measure |
| **Personal** | My Account, Keyboard |
| **Connections** | Connected Apps*, Server Certificate* |
| **System** | Users*, Sign-Ins*, Import and Export*, Backups*, Master Reset*, About |

\* Only an administrator is shown these.

**Find a page** by typing in **Search settings**, above the list: a page's name, or anything on it (*VAT*, say). What was found shows under the page's name, and **Enter** opens the first.

Each page says at its top what it's for and, at the right, who it's for: **Everyone in the shop** (kept with the shop's data, the same on every PC), **Only you, on every PC** (kept with your account), **Only you, on this PC**, or **This PC**. **More about this** opens the rest of what a page has to say.

**Save and Discard** are at the foot of a page, and can be pressed once something on it has changed. **Save** keeps every change on the page; **Discard** puts the page back as last saved. Leaving a page with changes you haven't saved, for another page, by closing Settings, by going to another screen or by closing the app, asks first: **Yes** saves them, **No** throws them away, and **Cancel** stays on the page.

Close Settings with its **✕** at the top right. **Esc** doesn't close it, so a stray press while you type does nothing. Going to another screen closes it too.

**The lists** are tables you type into: type into any cell, or into the last row to add one, then **Save**. **Remove** takes the picked row out,
and Save deletes it.

### Stock and Purchasing

**Near Expiry**: a lot expiring within this many days shows in orange, and on the Expiring report (30 unless changed).

**VAT**: the rate a purchase order's taxed lines are charged, on their amounts after discount (12% until it's saved).
Prices on purchase orders are typed without it. An order keeps the rate it had when it was submitted, so changing it here
changes only the orders still being typed. A database set up before VAT came reads 0% until the rate is saved here.

### Printing

How every printout is laid out, on every PC: the forms' slips and the reports, printed or saved as a PDF. Saving needs the
right to edit Settings.

- **Paper**: A4, Letter (short), Long (8.5 × 13 in) or Legal; **Orientation**, portrait or landscape; **Margins**, normal,
  narrow or wide. Under them it says how much of the paper each page prints on. Choose the same paper in the print window.
- **On Each Printout**: the **Shop Name** and an **Address Line** at the top of each printout (left empty, the shop's
  name as the window's title has it), a **Logo** beside them (**Choose…** a PNG or JPEG picture, at most 512 KB), a **Note
  at the Foot** of every page, and the **Type Size**.

### Categories

The categories items are filed in. A **Code Format** gives a new item in the category its code: with `FLR-####`, the
first is FLR-0001, then FLR-0002. The run of `#` is where the number goes, and as many `#` as there are digits. Leave it
empty to type each item's code yourself. A category an item is filed in can't be deleted.

### Departments

The departments that ask the warehouse for stock: Production, Store, Kitchen, Packaging, Utilities, and any other. None
is there to start with: add yours here, or type a new one's name on a requisition. Type into the last row to add one,
then click **Save**.
Each needs a name of its own. A requisition names the department asking, and its releases and returns keep it.

- **Remove** and **Save** delete a department no requisition names yet. One that's named can't be deleted, so its
  history stays whole: untick **Active** to take it out of use. A department out of use isn't offered on a new
  requisition; the requisitions that already name it keep it.

### Locations

The places stock is kept, each with its **Sublocations** (a shelf, a bin), a comma between each: `A1, A2, B1`, and its
**Address** if it's away from the shop. Sublocations are suggestions: one typed on a form that isn't listed is added.

- **Default**: the shop's default location, where new requisitions and receipt lines start for anyone who hasn't picked
  their own in My Account, and where imported items are put away. The **Warehouse** is the default to start with. Tick
  **Default** on another location to make it the default instead: only one location is, and it must be active.
- **Remove** and **Save** delete a location nothing uses yet, with its sublocations. The default can be deleted only once
  another is the default. A location that an item, a form or stock uses can't be deleted, so its history stays whole:
  untick **Active** to take it out of use. Anyone whose own default it was starts at the shop's default again.

### Units of Measure

The units stock is counted, bought and issued in: kg, sack, tray. Each
unit needs a name and an abbreviation of its own. **Remove** takes the picked row out, and Save deletes it, unless an
item uses it.

### My Account

Who you're signed in as.

- **Default Location**: where your new requisitions and receipt lines start, if not the shop's default (say you work
  from the Chiller). It's saved as you pick it. Leave it empty for the shop's default.
- To change your password, type your **Current Password**, then the **New Password** twice, and
click **Change Password**.

### Keyboard

**Vim keys** moves round the app and runs its commands from the keyboard. Off until you tick it, and kept for you on this PC.

### Connected Apps (administrators only)

The keys the shop's other apps ask MMS for things with. Each opens only what it was made for.

**TinapayanRMS** reads the price list: the items, and what each supplier sells them at. To connect it, pick **The price list, to
read** under **Opens**, click **Make a Key**, and copy the key into TinapayanRMS's Settings → TinapayanMMS on each PC that uses it.
**It shows only once.** It's told each price with VAT when the supplier is registered for it, except an item whose last order's line had
**VAT** unticked.

**TinapayanBMS** sees what the warehouse has, asks for production's materials, and says what never arrived. To connect it:
1. In **Users**, add a user for it alone, such as *TinapayanBMS*: not an administrator, with the **Edit** right in
   **Requisitions** and **Returns** and no other. Nobody signs in as it: give it a long password and forget it.
2. Here, pick **Production's requisitions** under **Opens**, that user under **Raised By**, pick **Production** under **Department**, and click **Make a Key**.
3. Copy the key into TinapayanBMS's Settings → MMS Server, on each PC that uses it. **It shows only once.**

**Last Used** says when each key last asked for something. **Remove** takes a key away at once, for a PC that's lost or
leaves the shop: make another for the PCs that stay. A requisition from TinapayanBMS shows on **Requisitions** like any
other, raised by that user, with who asked for it in its remarks, and waits for approval.

### Server Certificate (administrators only)

The fingerprint of MMS Server's certificate, as this PC trusts it. Each PC shows the server's the
first time it connects; trust it there only if it's the same.

### Users (administrators only)

Everyone who can sign in. Click **New User**, or a person in the list, then fill in:

- **User Name**: what they sign in with, with no spaces. **Full Name**: what forms show for what they did.
- **Password** for a new user. For someone already there, **New Password** gives them a new one; leave it empty to keep
  theirs.
- **Administrator**: every right, and Users. **Active**: untick it when someone leaves. They can't sign in any more,
  and anywhere they're signed in now ends, but what they did keeps their name.
- **Rights**, one row per part of MMS: **View** to see it, **Edit** to change it, and **Approve** where that part has
  something to approve (purchase orders, requisitions, and stock control's adjustments, counts and wastage). Ticking Edit
  or Approve ticks View too.

Click **Save**, at the foot of the page. Picking someone else before that asks about what you've changed. MMS always keeps at least one active administrator.

### Sign-Ins (administrators only)

- **Signed In**: who is signed in, on which PC, and when they were last active. Each person shows at most once for each
  PC. **End** signs that window out at its next step.
- **Signing In**: how many hours a sign-in lasts before the password is asked for again, and after how many idle minutes
  a window locks itself (0 for never). Click **Save**.

### Import and Export (administrators only)

Items, suppliers, their catalogs and stock as CSV files, which Excel opens and saves. **Export** saves a list; change it in Excel and
**Import** it again, or import a list of your own. A file's columns are read by the names in its first row, in any order:
a column it leaves out changes nothing.

- **Items**: found by **Code**, else by **Name**; a new one is added. Units are named by their abbreviation or name (add
  them in Units of Measure first), and the category, preferred supplier and default location by name (the shop's
  default location if none is given). A new item needs
  its **Standard Unit**, and a code unless its category gives one. **Net Weight**, **Length**, **Width** and **Height** are
  written with their unit: 360 g, 50 m.
- **Suppliers**: found by **Name**. **VAT Registered** is Yes or No.
- **Supplier Catalogs**: what each supplier sells, a row per supplier and item: **Supplier**, the item by **Code** or
  **Item** name, **Supplier's Code**, **Pack Unit**, **Pack Factor**, **Last Price** and **Lead Time Days**. A row adds
  the supplier to the item's Suppliers tab, or changes what's there.
- **Stock**: Export saves what's on hand by lot and place. Import brings in **opening stock**: a line for each lot at
  its place (**Code** or **Item**, **Lot**, **Expiry**, **Location**, **Sublocation**, **Quantity**, and the **Unit** if it
  isn't the item's standard one). It's posted as one adjustment (ADJ-2026-0001), and only once every line reads right.

An import says what it added and changed, and lists each line it refused, with why. The rest of an Items, Suppliers or
Supplier Catalogs file still goes in; a Stock file posts nothing until every line is right.

### Backups (administrators only)

MMS Server backs the data up once a day by itself, as it starts or within the hour after midnight, and before
every update. The newest 14 daily backups are kept. **Back Up Now** takes one at once. They're on the office PC, in
%ProgramData%\TinapayanMMS\Backups, which only its administrators can open: each one is the whole shop's data.
- **Also Copy To** is a second folder each daily backup is copied to as well, so a broken office PC doesn't take them
  all. It's a folder **on the office PC**, wherever you're typing: plug a USB stick in there, make a folder on it, type it
  in full (`E:\MMS Backups`) and click **Set**. The newest is copied at once. A folder inside someone's own OneDrive or
  Documents is closed to MMS Server, and it says so. **Stop Copying** stops it; what was copied stays. Each copy is the whole
  shop's data, and anyone who can open the folder can read it: keep the stick locked away, and on the PC's own disk use a
  folder only administrators can open.
- **Last Proved**: once a week the newest backup is restored into a scratch copy, which is then deleted, to prove it
  would bring the data back.
- While there's no second folder, a reminder shows across an administrator's window: **Set a Folder** opens this page, and
  **×** hides it until the app starts again. If daily backups stop for some days, or one won't restore, that shows there
  too, with why, until it's put right.

### Master Reset (administrators only)

Puts MMS back as it was the day it was installed. Every item, supplier, form, stock level and lot
goes, with every unit, category, location, department and other user, and every setting goes back to its default
(Warehouse is the only location again). Your own account stays and your window stays signed in; everyone else is
signed out and can't sign in again until you add them. Type **RESET** in capitals and your password, then click
**Reset Everything**. MMS Server backs the data up first (a `before-start-over` backup in **Backups**) and resets nothing
if it can't. If the reset was a mistake, that backup brings everything back: on the office PC, with MMS Server
stopped, `scripts\Setup-Database.ps1 -Database tinapayan -Backup <the backup>` restores it, and says first how to set
the data there now aside.

### About

Which version this is, what it runs on, and where its server and database are: the first things to look at when the app works
on one PC and not on another.

- **TinapayanMMS**: the app on this PC. Its **Version**, the PC's name, the versions of **Windows**, **.NET** and **WebView2** it
  runs on, and the folders it's installed in (**Folder**) and keeps its log in (**Logs**).
- **MMS Server**: the **Address** this PC reaches it at, its own **Version**, the PC it runs on with its Windows and .NET, and the
  **Database** it keeps: its name, MMS's **Section** of it, the **Database Server** (its PC and port) and the **PostgreSQL** version.

The app and the server should show the same version: if they don't, run the newer setup on the PC that's behind. If the server
can't be asked, its card says why in amber, and the rest still shows. **Copy** puts all of it on the clipboard, to paste into a
message when you ask for help: there's no password or key in it.

## 4. Items

Click **Items** on the bar down the left. The items are listed down the left in a folder for each category (and **No
Category** for those filed in none); type part of a code or a name into the search box to narrow the list.

- **Opening items.** Click an item to open it in a tab beside the list. The next item you click takes the same tab's
  place, unless you changed something in it: then it keeps its tab, marked with a dot, and the next opens in a new one.
  Double-click an item to keep it open in a tab of its own. Close a tab with its ✕; if it holds changes, you're asked
  whether to save them.
- **New Item** (the **+** above the list, or **New Item Here** on a folder's right-click menu) adds a row in the list:
  type the item's name there and press Enter, then fill in the rest and click **Save** (the disk icon).
- **Right-click** an item for **Move to** (another category), **Rename** (F2) and **Copy** (a new item like it, with
  "Copy" after its name). You can also drag items onto another folder. A move or a rename is saved at once; the bar under
  the list says what moved, with **Undo** to take it back.
- **Right-click** a folder for **New Folder** (a new category), **Rename Category** and **Delete Category** (only an empty
  one), and **Expand All** and **Collapse All**.

An item's tab has its **Name**, **Code** and **Category** at the top, under its figures, and two tabs along the bottom.
Above the figures: **Save**, **Undo** (Ctrl+Z), **Redo** (Ctrl+Y) and **Revert** (back to how it was last saved).

- **Code**: leave it empty, and the item takes its category's next code (shown greyed in the box).
- **Category**: pick one, or type a name that isn't one yet and leave the box: you're asked whether to add it (with the
  right to change Settings), and the item is filed in it. Cancel puts back the category it had.
- **Details**:
  - **Units.** The **Standard Unit** is what its stock is counted in (kg). A **Purchasing Unit** (sack) and an **Issuing
    Unit** (tray) are optional; beside each, type how many standard units one is: 25 for a 25 kg sack. The Bought In
    figure says it back: sack (= 25 kg).
  - **Reordering.** At or below the **Reorder Point** the item is due for reordering, and the **Reorder Quantity** is how
    much to order, both in the standard unit. **Preferred Supplier** is who to order from; the Last Supplier figure shows
    who it last came from.
  - **Storage.** The **Default Location** and its sublocation (a shelf, a bin) are where a receipt puts it away. Tick **Its
    lots have an expiry date** for an item that expires, and give its **Shelf Life** in days: a receipt suggests the expiry
    from it.
  - **Measurements** are of **one standard unit**: one tin, one tray, one roll. All are optional, and nothing in TinapayanMMS is
    worked out from them.
    - **Net Weight** is what's inside, without the tin or the wrapper, in g or kg. TinapayanRMS costs an ingredient by it, so a tin
      with its weight here is matched there without being asked how much one is. An item kept in kg or g needs none.
    - Picking another **Standard Unit** clears them, as a case doesn't weigh what a tin does.
    - **Length** does the same for tape and ribbon kept by the roll. **Width** and **Height** are for your own reference.
    - **Packaging counted by the piece needs none of them.** Make **piece** its standard unit, and the case, the ream or the tube its
      purchasing unit: 1 case = 600 pc.
  - **Active**: untick it for an item you don't keep any more. Items are never deleted.
- **Stock**: its lots on hand, each at its place, earliest expiry first, and the total. A lot within the near-expiry days
  (Settings → Stock and Purchasing) shows orange; one past its date shows red.
- **Stock Card**: every movement of its stock, oldest first, with what came in, what went out and the balance after it.
  A release or a return shows the department it went to or came back from. Click a form's number to open it.
- **Suppliers**: who sells it. Type into the last row to add one: the supplier, their code for it, their own pack if it
  isn't the purchasing unit (and how many standard units one is), the last price and the lead time. **Remove Supplier**
  takes the picked row out.

A unit, category, supplier or location an item uses can't be deleted. Once stock of an item has moved, its standard unit
stays as it is (rename the unit in Settings instead), and a location holding stock stays in use. If someone else saved the item while you had
changes in it, **Save** says so: close its tab without saving and open it again to see what they saved.

**One item for each brand.** Flour from two mills is two items, *All Purpose Flour, Swan* and *All Purpose Flour, Family*, each with
its own stock, suppliers and prices. TinapayanRMS can match several items to one of its raw materials and take their prices:
see **Connected Apps** in [Settings](#3-settings). To bring many in at once, fill in a file and use **Data** in Settings.

## 5. Suppliers

Click **Suppliers** on the bar down the left. The suppliers are listed down the left; click one to see it, or **New
Supplier** to add one, then fill in what you know:

- **Name**, which no other supplier has. **Contact Person**, **Phone**, **Email**, **Address**.
- **TIN**: the supplier's tax identification number, printed on purchase orders. **Terms**, as the supplier says them:
  30 days, COD.
- **Lead Time**: how many days a delivery usually takes after the order. Reorder Stock counts with it.
- **VAT**: tick it for a supplier registered for VAT. Their purchase order lines are taxed to start with.
- **Active**: untick it for a supplier you don't buy from any more. It's never deleted, so its receipts keep its name;
  tick **Show inactive** to see it in the list again.

Click **Save**. If someone else saved the same supplier while you were typing, Save says so: click the supplier again
to see what they saved. Under the form, **Catalog** lists the items the supplier sells, as each item's Suppliers table
has them: change them on the item. Seeing suppliers needs the Suppliers right's View, and changing them its Edit.

## 6. Receiving

Click **Receiving** on the bar down the left to record what comes in from a supplier with no purchase order: a receiving
report (RR). Goods against a purchase order are received on the order's **Receive** tab instead (7. Purchase Orders); the
reports that made are listed here too, each with a link to its order. The reports are listed down the left in **Drafts**
and **Posted**, newest first; search by number, date or supplier. Click one to open it in a tab, or **+** for a new one.

- At the top: the day it was **Received**, the **Supplier**, and their **Reference** (their delivery receipt or invoice
  number). A report made on an order shows its **Purchase Order**: click it to open the order.
- **Lines**, typed straight into the table: type into the last row to add one, Tab from cell to cell.
  - **Item**: pick it, and the line starts in its purchasing unit (a sack), at its default place, its expiry suggested
    from its shelf life.
  - **Quantity** and **Unit** (any of the item's units). **Standard** shows what it comes to in the item's standard unit.
  - **Lot**: the supplier's lot number. Leave it empty and posting names the lot after the receipt and line
    (RR-2026-0001/2).
  - **Expiry**: needed for an item that expires.
  - **Location** and **Sublocation**: where it's put away: the item's default place to start with, else your own default
    location, else the shop's. A sublocation typed that isn't listed yet is added.
  - **°C**: the temperature taken on arrival, for chilled and frozen goods.
  - **Rejected**, with a **Reason**: a line rejected on arrival doesn't come into stock.
- **Save** keeps it as a draft: no number, nothing in stock yet. **Delete** deletes a draft.
- **Post** asks first, then numbers it (RR-2026-0001) and brings its accepted lines into stock, each as a lot. The items'
  last supplier becomes this one. A posted receipt never changes: a mistake is put right by a return to the
  supplier or an adjustment.

**Returns to Supplier** (the arrow above Receiving's list) sends stock back: the day, the supplier and why, then a line
for each lot going back. Pick the item, then one of its lots at its place (each shows how much is there), and type how
much goes back, in the item's standard unit. **Post** takes it out of stock (RTV-2026-0001); a posted return never changes.
It's for stock bought without a purchase order: a lot that came only on orders goes back on its order's **Return** tab
(7. Purchase Orders), and the returns made there are listed here too, each with a link to its order.

## 7. Purchase Orders

Click **Purchase Orders** on the bar down the left. The orders are listed down the left by step: **Drafts**, **To
Approve**, **Declined**, **Approved**, **Open** (placed, and partly received: "· 40% received"), **Completed** (one
completed short says how much came: "· 75% received"), and **Cancelled**. Click one to open it, or **+** for a new one.

- **A new order**: the day **Ordered**, the **Supplier**, the day the delivery is **Expected**, where it's received into
  (**Receive Into**: your own default location to start with) and the **Supplier's Ref.** (their quotation or order
  number), then its lines, typed straight into the table:
  - **Item**: pick it, and the line starts in its purchasing unit at the supplier's last price, or else the price it was
    last ordered at. An item can be on more than one line: a free one, or the same item at two prices.
  - **Supplier's Code** shows the supplier's own code for the item, from its catalog.
  - **Quantity**, **Unit** and **Unit Price**, the price without VAT. Switching the unit works the price out for the new
    one (a sack at 1,250 is 50 a kilogram).
  - **Discount**: an amount off each unit, or, with **%** ticked, a percentage of the price. A line at 100% is given free.
  - **VAT**: ticked when VAT is charged on the line, as the supplier is registered or not to start with. Picking another
    supplier ticks or unticks every line to match it; untick a line the supplier doesn't charge VAT on.
  - **Amount**: the quantity times the price, less the discount.

  The figures above the lines add it up: **Subtotal** (every line before discount), **Discount** (when there is one),
  **VAT** at Settings → Stock and Purchasing' rate on the taxed lines' amounts, and **Total**. **Save** keeps it as a draft;
  **Delete** deletes a draft never submitted (an administrator can delete more: see below). **Copy** starts a new
  draft with the order's supplier, place and lines, dated today.
- **Submit** asks for its approval and numbers it (PO-2026-0001). Someone with the right to approve purchase orders, other
  than you, then **Approves** it or **Declines** it, saying why. A declined order is changed and submitted again.
- **An approved order**: confirm its prices and discounts with the supplier, typing any that changed. A line whose price
  after discount comes to more than the one approved sends the order back for approval; a lower one doesn't. **Place** it once it's ordered: the supplier's catalog takes its prices before discount, and
  deliveries can be received on its Receive tab.
- **Receive** a placed order's goods on its **Receive** tab, under the lines (the tab says how much has come: Receive
  (40%)). It needs Receiving's Edit right.
  - **Received** lists what has come, receipt by receipt (click a number to open the RR), rejected lines greyed.
  - **To Receive**: the day the goods came, the supplier's **Reference**, then a line for each lot that came. **Auto
    Fill** adds a line for each order line with what's still to come, in its unit, received into the order's place (else
    the item's), with its expiry from its shelf life; change a quantity to what actually came, type the lot, or add a
    line yourself and pick its **Order Line**. An item that came in two lots is two lines. Tick **Rejected**, with a
    reason, for what's sent back at the door: it doesn't come into stock and stays to come on the order (an order everything was rejected on stays placed).
  - **Save** keeps the lines to receive for later. **Receive** asks first, then posts them as a receiving report
    (RR-2026-0001): the accepted lines come into stock, each line priced at its order line's price after discount, and
    the order shows as partly received, or received once everything has come. The tab is then empty for the next
    delivery. More than is still to come can be received: Receive's question then starts by saying what's over ("More
    than was ordered: 1 sk of Flour (line 1)"), and the order line shows it ("5 of 4").
- **Return** goods that came on the order on its **Return** tab, next to Receive, once something has come. It needs
  Receiving's Edit right.
  - **Returned** lists what went back, return by return (click a number to open the RTV). The order's lines show it
    too: Received reads "3 of 4, 1 back".
  - **To Return**: the day it goes back and why, then a line for each lot going back. Pick the **Lot**: each of the
    lots the order's receipts brought in, at each place it's at now, with how much of it can go back from there; it
    starts with all of that, so change it to what goes. Returns count in the item's standard unit.
  - **Save** keeps the lines with the Receive tab's. **Return** asks first, then posts them as a return to the supplier
    (RTV-2026-0001) and takes them out of stock. More than came on a receipt, less what has gone back of it, is refused.
    A return doesn't make the order still to come again: for a replacement, copy the order or receive it with no order.
- **An order completes** by itself once everything ordered has come. **Complete Order** completes a placed order
  yourself: when some of it is still to come, it asks why the rest won't come. **Cancel Order** one nothing has come
  against. Either lets go of the lines waiting on its Receive tab; goods that came can still go back on its Return tab.
- **Reopen** a completed order to receive more against it (it asks first; it needs Purchase Orders' Edit right). It's
  open again, and what's still to come counts as on order for Reorder Stock, until it completes again.
- **An administrator can Delete any order nothing has come against**, at any step, approved, placed or cancelled
  included, with the lines waiting on its Receive tab. Its number isn't used again. Once anything has been received on
  it, even if all of it was rejected, it's kept: complete it or cancel it instead.

**Reorder Stock** (the calculator above the list) lists the items due: what's on hand, less what approved requisitions
haven't taken yet, plus what's on order, is at or below their reorder point. Each shows how much to order, in its purchasing unit, from its preferred supplier (or the last
one it came from) at their last price. Change a quantity, untick what to leave, and click **Make Purchase Orders**: a
draft for each supplier opens, to check and submit.

## 8. Requisitions

A department (production, the store, the kitchen, packaging, utilities) asks the warehouse for materials with a
requisition. Click **Requisitions** on the bar down the left. They're listed by step: **Drafts**, **To Approve**,
**Rejected**, **To Release** (approved, and partly released) and **Done** (released, closed short or cancelled). Search
by number or by department. Click one to open it, or **+** for a new one.

- **A new requisition**: the **Department** asking for it (from Settings → Departments: type a name that isn't one yet
  and leave the box to be asked whether to add it, with the right to change Settings), the day it's **Asked**, the day
  it's **Needed**, and where it's issued from (**Issue From**: your own default location to start with, else the
  shop's). Then a line for each item: pick it, and type how much. A line starts in the item's issuing unit (a bag, say);
  switch to another of its units if you like. **Save** keeps it as a draft; **Delete** deletes a draft never submitted.
- **Submit** asks for its approval and numbers it (MRS-2026-0001). Someone with the right to approve requisitions, other
  than you, opens it (the clipboard in the title bar counts what waits for them), types in the **Approved** column how much
  of each line is approved (what was asked, to start with, and never more), then clicks **Approve**. Or **Reject** it,
  saying why: a rejected requisition is changed and submitted again.
- **An approved requisition** waits to be released. **Close Short** one whose rest won't be released, saying why;
  **Cancel** one nothing has been released against.

**Releasing** (with the right to release): open an approved requisition and click **Release**. Under its lines, the lots
to take are proposed: only lots still in date on the day it's needed, from where it's issued from first (the earliest
expiry first), then from anywhere else, marked **Elsewhere**. Change a lot or a quantity, add or remove a row, and check
the total under the table: it's in orange while less is picked than is still to come. Type who **Received** the
materials, then **Post Release**: it's numbered (MIS-2026-0001), the lots leave stock at once, and the requisition shows as
partly released, or released once everything has gone. Release again later for the rest. A lot with too little left, or
past its date on the day, is refused, saying which.

## 9. Returns

What a department didn't use comes back with a return. Click **Returns** on the bar down the left; they're listed as
**Drafts** and **Posted**, and searched by number or department.

- **A new return**: the day it's **Returned**, the **Department** the materials went to (those with something still
  out), and any remarks. Then a line for each lot coming back: pick one of the department's releases (each shows its
  item, lot, place, and how much is still out), and type how much comes back, in the item's standard unit. Switching
  the department takes away another department's lines.
- **Save** keeps it as a draft. **Post** numbers it (RTS-2026-0001) and brings the lines back into stock, to the lot and
  place they left. Nothing comes back beyond what was released less what came back before. A posted return never changes.

## 10. Stock Control

Click **Stock Control** on the bar down the left. It has four views, switched by the buttons above each list:
**Wastage**, **Adjustments**, **Count Sheets** and **Transfers**. Each lists its forms by step; click one to open it, or **+**
for a new one. Every change to stock here is in the item's standard unit (kg, say).

- **Wastage** records stock that's spoiled, spilled or past its date. For each line, pick the item, then the lot at its
  place (each shows how much is there), type how much was wasted, and pick why: Expired, Damaged, Spoiled, Spilled,
  Pests or Other. **Submit** numbers it (WR-2026-0001) and asks for its approval. Someone with the right to approve stock
  control, other than you, opens it and clicks **Approve**: the wasted stock leaves at once. Or **Decline** it, saying why.
- **Adjustments** set a lot's quantity right. Pick the lot at its place, then type the **New Qty** or the **Difference**
  (each fills the other in). For stock found that no lot holds, or opening stock, type a **New Lot** (and its expiry, if
  the item tracks expiry) and where it is, instead of picking a lot: a new lot only brings stock in. It's submitted
  (ADJ-2026-0001) and approved or declined as wastage is, and posted on approving.
- **Count Sheets** count what's on the shelves. Add lines with **Add by Item** (every lot of an item, wherever it is) or
  **Add by Location** (every lot at a place); **Save** numbers the sheet (CS-2026-0001). **Start Count** notes how much of
  each lot the system holds at that moment (**Expected**). Type each line's **Counted** as you count; the **Difference** shows
  beside it. Releases and returns may go on while you count: only the difference from the moment the count started is
  applied. **Complete** (with the right to approve stock control) applies each counted line's difference; a line left blank
  changes nothing. **Cancel Count** drops a sheet that won't be finished.
- **Transfers** move stock from one place to another. Pick **From** and **To** above the table (and a shelf, if you like),
  then **Add by Location** to bring every lot at the From place, or add lines one at a time. Type how much of each moves.
  **Post** numbers it (ST-2026-0001) and moves it at once.

A posted form never changes: correct one with another form. Nothing may leave stock beyond what a lot holds at its place;
the refusal says which lot, where, and how much is there.

## 11. Reports

Click **Reports** on the bar down the left. Each report is a tab, worked out from every movement of stock, so a report as
of an earlier day shows the stock as it was then. Click a heading to sort, and its funnel to filter. **Excel** and **CSV**
save the table as it's shown, in its order and with its filters. Double-click a row to open its item (or, in Purchase
Order Status, its order).

- **Stock on Hand**: every lot at every place at the end of the day picked under **As of**, in the item's standard unit,
  and in its purchasing unit when it has one (**Bought In**).
- **Stock Card**: pick an item and two days. Every movement between them, with the balance after each, and the balance
  before the first day (**Opening**) and after the last (**Closing**). A transfer moves stock within the warehouse, so the
  balance stays as it was.
- **Consumption per Department**: what each department took of each item between two days: what was released to it,
  less what came back to stores.
- **Low Stock**: the items at or below their reorder point, with what's on order. Purchase Orders' **Reorder Stock** makes
  the orders.
- **Expiring**: the lots with stock past their expiry, or within Settings → Stock and Purchasing' near-expiry days, soonest first.
- **Purchase Order Status**: every line of every order past its draft: ordered, received, what of it went back on the
  order's Return tab, and still to come while it's on order.

## 12. Installing and updating

Your administrator installs TinapayanMMS on each PC with its setup, `TinapayanMMS-Setup-1.0.<n>.exe`. It's one file that
runs in a terminal window, saying each step as it does it. Windows asks for an administrator as it starts. It installs
whatever the PC lacks, downloading it: the .NET 11 runtimes, Microsoft Edge WebView2, and on the server's PC PostgreSQL
19 with pgAdmin. `TinapayanMMS-Setup-1.0.<n>-Offline.exe` carries all of them, for a PC with no internet. Setup isn't
signed yet, so Windows may warn before its first run on a PC: choose **More info**, then **Run anyway**.

**If anything goes wrong, setup puts everything back.** A failure, Ctrl+C, the window closed, or the PC losing power
part-way: TinapayanMMS goes back to how it was before setup started, the shop's data included, and the screen says
`TinapayanMMS is as it was`. After a power cut, Windows finishes putting it back as it starts, and so does the next
setup. What setup installed before TinapayanMMS (.NET, PostgreSQL) stays, so a second try doesn't download it again.

- **The server's PC first** (the office PC, which keeps the shop's data): answer **The server's PC**. Setup lists what
  it will do, then installs PostgreSQL 19 with a postgres password it makes, the app and MMS Server, which starts as a
  Windows service with the PC. At the end it shows the address the other PCs use and the certificate's fingerprint (the
  app shows it in **Settings → Server Certificate** too), and offers to show the postgres password, for pgAdmin. That password is
  kept on the PC for its administrators alone (`%ProgramData%\Tinapayan\Postgres\pgpass.conf`), so no setup of the shop's
  apps asks for it again. Where PostgreSQL 19 was installed before, by someone else, setup asks for its postgres password
  once, and checks it there and then. PostgreSQL is on port 5432, its own, as TinapayanRMS has it: where the PostgreSQL
  19 there listens on another port, or something else already has 5432, setup says so and changes nothing. If Windows
  takes the PC's network for a Public one, setup says so: set it to Private in **Settings → Network & internet**, or the
  other PCs can't reach MMS Server.
- **Then each workstation**: answer **A workstation**. Setup looks for MMS Server on the shop's network and offers the
  one it finds; or type the server's PC's name (office-pc). It shows the server's certificate fingerprint: compare it
  with the server's PC's, and answer yes to trust it, so the app connects without asking (otherwise the app shows it the
  first time it connects, §2). The app goes in Program Files, with shortcuts in the Start menu and on the Desktop for
  every Windows user.
- **An update** is the newer setup, run the same way: it keeps the PC as it was (its role and the server's address)
  and asks nothing but to go ahead. On the server's PC, MMS Server backs the data up before it brings it up to the new
  version. Where MMS still has a database to itself (*tinapayanmms*), setup says so and moves the data into *tinapayan*,
  the one database the shop's apps share, each in a part of its own that the others can't open: it counts every table's
  rows before and after, and puts everything back if they differ. The old database stays on the PC, kept only to be read.
  That once, setup asks for the *postgres* password if no setup on the PC keeps it yet. It updates a TinapayanMMS the older installer (`TinapayanMMS-1.0.<n>-x64.msi`) installed, too.
- **Setup run again**, or **Modify** in **Settings → Apps**, offers to make a workstation the server's PC, to stop
  being the server's PC (the shop's data stays), to change the server's address, to repair TinapayanMMS, or to
  uninstall it.
- **Uninstalling** removes the app, and MMS Server on the server's PC. PostgreSQL, pgAdmin, .NET and the shop's data
  stay, so installing again later asks for nothing.
- **Several of the shop's apps at once**: `TinapayanSystems-Setup-1.0.<n>.exe` is one file with all four. It shows which the
  PC has, with those to update chosen already (all of them on a PC with none): **Up** and **Down** move, **Space** chooses
  or leaves out, **Enter** goes on. It asks once where the shop's data is, then runs each app's own setup in turn, which
  asks only what's left. The PC that holds the data is the server's PC. An app that fails is put back as it was and those
  done before it stay: run the file again for the rest.
- **For IT**: `TinapayanMMS-Setup-1.0.<n>.exe --server --yes`, or `--workstation office-pc --fingerprint <fingerprint>
  --yes`, installs asking nothing; `--layout <folder>` copies setup and every prerequisite into a folder for a PC with no
  internet; `--help` lists them all. Exit codes: 0 done, 1602 cancelled, 1603 failed (and put back). Each run's log is
  in `%ProgramData%\TinapayanMMS\Setup\Logs`.
- **If an update goes wrong after it's done**, `Undo-Update.ps1` (in the Scripts folder, on the server's PC, as an
  administrator) puts the data back as it was before the update and keeps the updated data aside. If that update was the one that
  moved the data into *tinapayan*, MMS Server goes back to the database it had before. With `-Setup <older
  setup>` it installs the older version too, or with `-Msi <older installer>` for a version from before setup.
