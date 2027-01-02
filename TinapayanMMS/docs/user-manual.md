# TinapayanMMS User Manual

TinapayanMMS keeps the warehouse's raw and packaging materials: what comes in from suppliers, what is handed over to the
departments and what comes back, and how much is on each shelf. This manual explains each screen and
how to do the everyday jobs. It does not assume any technical knowledge.

## 1. Key ideas

- **Items** are the materials the warehouse keeps: flour, sugar, butter, eggs, packaging. Each has a name of its own.
- **Units.** Every item is counted in one unit, its **standard unit** (for flour, kg). It may also be purchased in a
  **purchasing unit** (a sack, which is 25 kg) and issued in an **issuing unit**. You can type a quantity in any of an
  item's units; the application turns it into the standard unit for you, and keeps what you typed. Its **counting unit** is the one you
  count it in on the shelf.
- **Locations** are where stock is kept (the Warehouse, the Chiller, the Freezer), and **sublocations** the shelf or
  bin within one.
- **Departments** take materials from the warehouse: production, the store, the kitchen, packaging, utilities. Each
  material transfer names the department it goes to, and a return to storage the department it comes back from.
- **Stock is kept by place.** An item's stock is how much of it is at each location and shelf, as inFlow keeps it: there
  are no lot numbers or expiry dates to type in. Check dates on the shelf itself.
- **Forms.** Everything that moves stock is a numbered form: a material transfer (MT), a return (RTN), a wastage
  report (WR), an adjustment (ADJ), a count sheet (CS), a stock transfer (ST). A material transfer and a return are saved
  as drafts and move stock only on **Transfer** or **Return**, which locks them; **Reopen** unlocks one to correct, and
  the next Transfer or Return moves only what changed. A count sheet is locked by **Complete** and reopened the same way. A wastage report,
  an adjustment or a stock transfer you have posted cannot be changed: a mistake is put right by another form. Goods from a supplier come in on the purchase
  order itself, under its own number, and its Receive tab is corrected by saving it again.
- **Nothing waits for an approval.** A purchase order is open once it is saved, a material transfer is transferred as
  it is typed in, and wastage, adjustments and counts are posted by anyone who has the right to change Stock Control.
- **Signing in.** Everyone has their own user name and password. What you can see and do depends on the rights your
  administrator gave you.
- **Numbers** always use a dot for decimals and a comma for thousands, whatever Windows' region setting.

## 2. Signing in

TinapayanMMS works through **MMS Server**, which runs on the office computer that keeps the data. Every computer's application connects to
it, so everyone sees the same stock.

- **The first time a computer connects**, it may show the server's **fingerprint**: a long line of letters and numbers. Ask
  your administrator to compare it with the one written down when the server was set up. Only if they are the same, click
  **Trust Certificate**. If the application says the certificate *has changed*, do not trust it: call your administrator.
- **The very first time anyone uses MMS**, it asks for the first administrator's account: a **User Name**, a **Full
  Name** and a **Password** typed twice. That person then adds everyone else in Settings → **Users**.
- **Every other time**, type your own **User Name** and **Password**, then **Sign In**. A password has at least 8
  characters.
- **The window locks itself** after a while without use (15 minutes unless your administrator changed it), and when you
  click the padlock in the title bar. It shows whose it is: type your password to go on where you left off. **Switch User** signs
  you out, for another person to sign in at this computer: anything you left unsaved is lost.
- **Closing the application signs you out.** You are signed in once on each computer: if the application could not sign out as it closed (MMS
  Server out of reach, or the computer switched off), signing in again on that computer ends the old sign-in.
- **If the application says it cannot reach MMS Server**, the office computer may be off or the network down. Click **Try Again** once
  it is back. After a power cut, MMS Server is back by itself within a minute or so of the office computer starting. If it says so
  as you save, save again: a new form is never saved twice. If it then says **Already saved, without your last changes**,
  the first try had reached MMS Server: open the form from the list and make your last changes there.
- **If the application says that this computer and MMS Server have different versions**, one of the two missed an update. Nobody can sign
  in on this computer until they are the same: the message says which computer to update and with which setup (§11). If that is the office
  computer, click **Try Again** once it is done. An application that was open while the office computer was updated says so at the next thing you
  do, and saves nothing more: note down what you were typing, then close it and update it. If its window is locked, your
  password still opens it for that.
- **Changes show by themselves.** What someone saves on another computer appears on yours without refreshing: a list updates
  as you look at it. A form you are typing into keeps what you typed; if the record was changed meanwhile, its **Save**
  says so, and you open it again to see what was saved. After MMS Server was away, your screens catch up by themselves
  within some 10 seconds of its being back.
- **Home** is what the application opens on, and the first entry in the Menu. Along the top are shortcuts to what is used most. Under them,
  **Low Stock** lists the items at or below their reorder point, and **To Receive** the purchase orders with goods still to
  come, the soonest expected first, a date gone by in red. Click an item or an order to open it. Both keep up by themselves.
  What you select on Home takes the place of Home in its tab. If another tab has it already, you go to that one, and this Home closes.
- **The Menu** (the three lines at the left, under the title bar, or **F10** anywhere) has everything the application does, by module:
  **General**, **Purchasing**, **Inventory**, **Reports** and **Settings**. It opens on the module of the screen you are on.
  Point at a module to see what is in it, and click an entry to open it. From the keyboard, Up and Down move, Right goes to
  the entries, Left goes back, **Enter** opens one and **Esc** closes the Menu; so does a click anywhere else.
  A **New** entry starts a blank record from whatever screen you are on. An entry set in under a list opens it with only some
  of its records, and the list says which above its table; the **✕** there, or the list's own entry, brings them all back.
- **Tabs.** The tabs are along the top, beside the Menu. Whatever you select, in the Menu, in Find, on Home or in a list, opens in the tab
  you are on, in place of what it shows. To keep what is there and open something else, click the **+** after the last tab first: it adds a
  tab with **Home** in it, to select from. Click a tab to go to it: each stays as you left it, with what you have typed.
  - If the tab holds changes you have not saved (a dot on it), you are asked before something else takes its place: **Yes** saves them, **No** throws them
    away, and **Cancel** stays.
  - An item or order you open from inside another screen, such as an item's order in its history or a row of a report, gets a tab of its own beside it.
  - A record is open in one tab at a time. Select one that another tab has, and you go to that tab.
  - The arrows before the tabs, or **Alt+Left** and **Alt+Right**, go back and forward through what the tab you are on has shown.
  - **✕** closes a tab, asking first if it holds changes, and the one after it shows. The only tab has no ✕. From the keyboard, **Ctrl+Tab** goes to the next
    tab, **Ctrl+Shift+Tab** to the one before, and **Ctrl+W** closes the one showing.
  - A tab keeps its screen's name, such as **Purchase Orders** or **Items**, whichever record you open in it. Point at it to see which one that is.
  - With more tabs than fit, **‹** and **›** show after them: click one to scroll to the rest, or roll the mouse wheel over the tabs. At most
    **20** can be open: for another, close one first.
- **A record screen opens on a new form**, ready to type in. Click a record in its list to open that instead.
- **What you see depends on your rights.** A screen you have no right to see is not in the Menu, on Home or in Find.
- **Find** (the magnifier in the title bar, or **Ctrl+K** anywhere): type part of an item's, supplier's or screen's name, or of a
  form's number (PO-2026, MT-0012), and press **Enter** to open the best match on its own screen. Up and Down select
  another.
- **A form's buttons** are in one order on every form: **Print**, **Export to Excel**, **Copy to New**, **Save**, **Undo**, **Redo**, **Revert** and **Delete**, those
  it has, then its own, with the one that finishes it (**Post**, **Transfer**, **Return**, **Complete**) last.
- **Print**: every form but an item's has a printer button first. It shows the form's slip as it is on the screen now, with
  lines to sign at the foot; a form not yet numbered is marked as a draft. A count sheet prints **blind, for counting**
  (without what the system holds) or **with expected quantities**. Each report's **Print** prints its table as you have
  it sorted and filtered. In the preview, **Print** opens Windows' print dialog, and **Export to PDF** saves a PDF.
- **Export to Excel**, beside Print, saves the form's lines as a workbook, in the order shown, where the Save dialog says. On a form with
  tabs (an item, a supplier, a purchase order) it saves the table of the tab you are on, and is grey on a tab without one.
- **The top of a form** has what you type on the left, and on the right what the form says of itself: its number, its status, who made it
  and when it was posted. **Remarks** are under its lines.
- **A status's colour**, in a list of forms and on a form, says how far along it is: grey is a draft, blue is open or being counted, amber
  is partly or all received, green is finished, and red is cancelled or declined.

## 3. Settings

Choose **All Settings** in the Menu, under **Settings**; the Menu has some of the pages by name too. Its entries are listed down its
left. One with several pages has them as tabs at its top:

| Entry | Pages |
|---|---|
| **Company** | Details (Company), Printing |
| **Stock and Purchasing** | Stock and Purchasing |
| **Lists** | Categories, Departments, Locations, Taxing Schemes, Units of Measure |
| **Personal** | My Account, Keyboard |
| **Connections**\* | Connected Applications*, Server Certificate* |
| **Users**\* | Users*, Sign-Ins* |
| **Data**\* | Backups*, Import and Export*, Master Reset* |
| **About** | About |

\* Only an administrator is shown these. Where this manual says Settings → Printing, it names the page, whichever entry it is in.

**Find a page** by typing in **Search settings**, above the list: a page's name, or anything on it (*VAT*, say). Under the page's name is what was found, or the entry it is in, and **Enter** opens the first.

Each page has its name at its top and, beside it, who it is for: **Everyone in the business** (kept with the business's data, the same on every computer), **Only you, on every computer** (kept with your account), **Only you, on this computer**, or **This computer**.

**Save and Discard** are at the foot of a page, and can be pressed once something on it has changed. **Save** (**Ctrl+S**) keeps every change on the page; **Discard** restores the page as last saved. Leaving a page with changes you have not saved, for another page, by closing Settings, by going to another screen or by closing the application, asks first: **Yes** saves them, **No** discards them, and **Cancel** stays on the page.

Close Settings with its **✕** at the top right. **Esc** does not close it, so a stray press while you type does nothing. Going to another screen closes it too.

**The lists** are tables you type into: type into any cell, or into the last row to add one, then **Save**. **Remove** takes the selected row out,
and Save deletes it.

### Company

The company's details, kept with the business's data, the same on every computer. Saving needs the right to edit Settings.

- **Company Name**: the name in the application's title bar and on the Windows taskbar, and at the top of each printout. It is
  *Tinapayan Festival Bakeshoppe* until you save another. It cannot be empty.
- **Address**: printed under the name, on one line.
- **Logo**: **Choose…** a PNG or JPEG picture, at most 512 KB, printed beside them. **Remove** takes it away.

Each takes effect when you press **Save**, on the other computers too.

### Stock and Purchasing

**Negative Stock**: off to start with, and the warehouse is then refused a material transfer, stock transfer, wastage, return or
adjustment of more than is at a place — "Only 10 kg of Flour is at Warehouse/A1, short of the 10.5 kg it would take." Select **Below Zero** where goods often come before their delivery is typed in, and the warehouse can hand them over
anyway:

- The form asks before it posts, naming what goes below 0: "This takes stock below 0. Flour at Warehouse/A1: 10 kg on
  hand, 10.5 kg going out, leaving -0.5 kg." Say Yes and it posts; say No and nothing is posted.
- A place sitting at 0 stays on the picking list, so the warehouse can hand over the delivery that has come but is not typed in:
  select that place manually, as a line starts where there is stock.
- The level shows as a minus until the delivery is typed in, which takes it back up. A minus means a receipt is missing,
  not that the stock is wrong; a count (Stock Control → Count Sheets) puts right what the shelf really holds.
- Clear it again and the levels already below 0 stay as they are, but nothing may go further below.

A count sheet warns too. It removes the difference from what was expected as the line was added, so if a place is
emptied while the count is going on, Complete can take it below 0; the warning names what is on hand now, which is the
sign the sheet's figures are stale. Remove the line and add it again to count against what is there.

**Receiving**: whether a purchase order's Receive tab, a return's lines and an item's Storage table have a **Sublocation**
column, off to start with. Off, the Receive tab leaves it out, for the rows waiting and the rows received alike: goods put away at their item's own location go to the item's
sublocation there, and anywhere else to none, even where a shelf was typed before the column was turned off. A row
already in stock keeps the shelf it came in on. Select it if your business says which shelf or bin each delivery goes on.

A purchase order, a return or an item already open shows the change at once. The delivery's slip is printed as before.

### Printing

How every printout is laid out, on every computer: the forms' slips and the reports, printed or saved as a PDF. Saving needs the
right to edit Settings.

- **Paper**: A4, Letter (short), Long (8.5 × 13 in) or Legal; **Orientation**, portrait or landscape; **Margins**, normal,
  narrow or wide. Under them it says how much of the paper each page prints on. Choose the same paper in the print window.
- **On Each Printout**: a **Footer Note** at the foot of every page, and the **Type Size**. The name, address and logo at the
  top are on the **Company** page.

### Categories

The categories items are filed in: Flour, Dairy, Packaging. They are what the Items screen's Category column and the
reports file an item under. A category an item is filed in cannot be deleted.

### Departments

The departments the warehouse hands materials to: Production, Store, Kitchen, Packaging, Utilities, and any other. None
is there to start with: add yours here, or type a new one's name on a material transfer. Type into the last row to add one,
then click **Save**.
Each needs a name of its own. A material transfer names the department it goes to, and a return to storage the one it comes back from.

- **Remove** and **Save** delete a department no transfer or return names yet. One that is named cannot be deleted, so its
  history stays whole: clear **Active** to remove it from use. A department out of use is not offered on a new
  transfer; the forms that already name it keep it.

### Locations

The places stock is kept, each with its **Sublocations** (a shelf, a bin), a comma between each: `A1, A2, B1`, and its
**Address** if it is away from the business. Sublocations are suggestions: one typed on a form that is not listed is added.

- **Default**: the business's default location, where new material transfers and receiving rows start for anyone who has not selected
  their own in My Account, and where imported items are put away. The **Warehouse** is the default to start with. Select
  **Default** on another location to make it the default instead: only one location is, and it must be active.
- **Remove** and **Save** delete a location nothing uses yet, with its sublocations. The default can be deleted only once
  another is the default. A location that an item, a form or stock uses cannot be deleted, so its history stays whole:
  clear **Active** to remove it from use. Anyone whose own default it was starts at the business's default again.

### Taxing Schemes

What a purchase order is taxed at: each scheme's **Name** (*VAT*, *No Tax*), the **Tax Name** the order's totals and its
slip show (*VAT*), and its **Rate %**, from 0 to 100. **VAT** at 12% and **No Tax** at 0% are there to start with. A
purchase order's **VAT** box, under its lines, offers each one with a rate, and that rate is charged on every line's amount after
discount; a supplier can name the one their orders start on.

- An order takes its scheme's rate each time it is saved until something is received on it, then keeps it: changing a
  rate here changes only the orders nothing has come against, at their next save.
- **Remove** and **Save** delete a scheme no supplier or order names. One that is named cannot be deleted: clear
  **Active** to remove it from use. A scheme out of use is not offered on a new order or supplier; those that name it keep it.
- The order's **✎** beside its VAT opens this page over the order, what you have typed on it kept.

### Units of Measure

The units stock is counted, purchased and issued in: kg, sack, tray. Each
unit needs a name and an abbreviation of its own. **Remove** takes the selected row out, and Save deletes it, unless an
item uses it.

### My Account

Who you are signed in as.

- **Default Location**: where your new material transfers and receiving rows start, if not the business's default (say you work
  from the Chiller). It is saved as you select it. Leave it empty for the business's default.
- To change your password, type your **Current Password**, then the **New Password** twice, and
click **Change Password**.

### Keyboard

**Vim keys** moves round the application and runs its commands from the keyboard. Off until you select it, and kept for you on this computer.

### Connected Applications (administrators only)

The keys the business's other applications use to request data from MMS. Each opens only what it was made for.

**TinapayanRMS** reads the price list: the items, and what each supplier sells them at. To connect it, select **The price list, to
read** under **Opens**, click **Make a Key**, and copy the key into TinapayanRMS's Settings → TinapayanMMS on each computer that uses it.
**It shows only once.** It is told each price as you paid it, with any VAT in it.

**TinapayanBMS** sees what the warehouse has. To connect it:
1. In **Users**, add a user for it alone, such as *TinapayanBMS*: not an administrator, with no right. Nobody signs in
   as it: give it a long password and forget it.
2. Here, select **Production's stock, to read** under **Opens**, that user under **Requests As**, select **Production** under **Department**, and click **Make a Key**.
3. Copy the key into TinapayanBMS's Settings → MMS Server, on each computer that uses it. **It shows only once.**

**Last Used** says when each key last asked for something. **Remove** takes a key away at once, for a computer that is lost or
leaves the business: make another for the computers that stay. MMS takes no requisitions from TinapayanBMS: production's paper
slip is typed in at the warehouse as a material transfer (section 7).

### Server Certificate (administrators only)

The fingerprint of MMS Server's certificate, as this computer trusts it. Each computer shows the server's the
first time it connects; trust it there only if it is the same.

### Users (administrators only)

Everyone who can sign in, listed as a table: each person's **Name**, **User Name** and **Role** (Administrator or
User), someone made inactive greyed. Click **New User**, or a person in the list, then fill in:

- **User Name**: what they sign in with, with no spaces. **Full Name**: what forms show for what they did.
- **Password** for a new user. For someone already there, **New Password** gives them a new one; leave it empty to keep
  theirs.
- **Administrator**: every right, and Users. **Active**: clear it when someone leaves. They cannot sign in any more,
  and anywhere they are signed in now ends, but what they did keeps their name.
- **Rights**, one row per part of MMS: **View** to see it, and **Edit** to change it. Selecting Edit selects View too.

Click **Save**, at the foot of the page. Selecting someone else before that asks about what you have changed. MMS always keeps at least one active administrator.

### Sign-Ins (administrators only)

- **Signed In**: who is signed in, on which computer, and when they were last active. Each person shows at most once for each
  computer. **End** signs that window out at its next step.
- **Signing In**: how many hours a sign-in lasts before the password is asked for again, and after how many idle minutes
  a window locks itself (0 for never). Click **Save**.

### Import and Export (administrators only)

Items, suppliers, their catalogs and stock as CSV files, which Excel opens and saves. **Export** saves a list; change it in Excel and
**Import** it again, or import a list of your own. A file's columns are read by the names in its first row, in any order:
a column it leaves out changes nothing.

- **Items**: found by **Name**; a new one is added. Units are named by their abbreviation or name (add them in Units of
  Measure first), and the category, preferred supplier and default location by name (the business's default location if none
  is given). **Inventory Type** is Stocked or Non-stocked (blank is stocked). A new item needs its **Standard Unit**. **Counting Unit** is one of the item's units (blank is the standard
  one): set many at once here. **Net Weight**, **Length**, **Width** and **Height** are written with
  their unit: 360 g, 50 m. An item is renamed on the Items screen, not by an import: a file naming an item the business
  has not got adds it.
- **Suppliers**: found by **Name**. **Taxing Scheme** is a scheme's name, as in Settings → Taxing Schemes (add it there
  first), or blank for none.
- **Supplier Catalogs**: what each supplier sells, a row per supplier and item: **Supplier**, the **Item** by name,
  and **Last Price**: what one of the item's purchasing unit costs (its standard unit if it has none), with any VAT in it. Left
  blank, it clears the price there is until the next delivery; a file without that column
  changes no price. If the file
  also has a **VAT** column, a price it calls *VAT Exclusive* has the VAT added as it is imported. A row adds the supplier to the item's Suppliers tab, or changes what is there.
- **Stock**: Export saves what is on hand at each place. Import brings in **opening stock**: a line for each item at a
  place (**Item** by name, **Location**, **Sublocation**, **Quantity**, and the **Unit** if it is not the item's standard
  one). A file saved before lots were removed still goes in: its Lot and Expiry columns are passed over. It is posted as one adjustment (ADJ-2026-0001), and only once every line reads right.

An import says what it added and changed, and lists each line it refused, with why. The rest of an Items, Suppliers or
Supplier Catalogs file still goes in; a Stock file posts nothing until every line is right.

### Backups (administrators only)

MMS Server backs the data up once a day by itself, as it starts or within the hour after midnight, and before
every update. The newest 14 daily backups are kept. **Back Up Now** takes one at once. They are on the office computer, in
%ProgramData%\TinapayanMMS\Backups, which only its administrators can open: each one is the whole business's data.
- **Also Copy To** is a second folder each daily backup is copied to as well, so a broken office computer does not take them
  all. It is a folder **on the office computer**, wherever you are typing: plug a USB stick in there, make a folder on it, type it
  in full (`E:\MMS Backups`) and click **Set**. The newest is copied at once. A folder inside someone's own OneDrive or
  Documents is closed to MMS Server, and it says so. **Stop Copying** stops it; what was copied stays. Each copy is the whole
  business's data, and anyone who can open the folder can read it: keep the stick locked away, and on the computer's own disk use a
  folder only administrators can open.
- **Last Proved**: once a week the newest backup is restored into a scratch copy, which is then deleted, to prove it
  would bring the data back.
- While there is no second folder, a reminder shows across an administrator's window: **Set a Folder** opens this page, and
  **×** hides it until the application starts again. If daily backups stop for some days, or one will not restore, that shows there
  too, with why, until it is put right.

### Master Reset (administrators only)

Restores MMS to its state when it was installed. Every item, supplier, form and stock level
goes, with every unit, category, location, department and other user, and every setting goes back to its default
(Warehouse is the only location again). Your own account stays and your window stays signed in; everyone else is
signed out and cannot sign in again until you add them. Type **RESET** in capitals and your password, then click
**Reset Everything**. MMS Server backs the data up first (a `before-start-over` backup in **Backups**) and resets nothing
if it cannot. If the reset was a mistake, that backup brings everything back: on the office computer, with MMS Server
stopped, `scripts\Setup-Database.ps1 -Database tinapayan -Backup <the backup>` restores it, and says first how to set
the data there now aside.

### About

Which version this is, what it runs on, and where its server and database are: the first things to look at when the application works
on one computer and not on another.

- **TinapayanMMS**: the application on this computer. Its **Version**, the computer's name, the versions of **Windows**, **.NET** and **WebView2** it
  runs on, and the folders it is installed in (**Folder**) and keeps its log in (**Logs**).
- **MMS Server**: the **Address** this computer reaches it at, its own **Version**, the computer it runs on with its Windows and .NET, and the
  **Database** it keeps: its name, MMS's **Section** of it, the **Database Server** (its computer and port) and the **PostgreSQL** version.

The two always show the same version, as MMS Server works with no application of another one (§2). If the server
cannot be asked, its card says why in amber, and the rest still shows. **Copy** puts all of it on the clipboard, to paste into a
message when you ask for help: there is no password or key in it.

## 4. Items

Choose **Item List** in the Menu, under **Inventory**. The items are listed down the left as a table, ruled like a spreadsheet down to
the foot of the list as every list is, a row each, in three columns:
the item's **Name**, the **Category** it is filed in (a dash for none), and the **Stock** it has on hand in its standard
unit (**Non-stocked** for an item whose stock is not kept). Type part of a name into the search box to narrow the list.

- **The order.** Click a column's header to put the table in its order, and click it again to turn it about (the arrow
  says which way). It opens in order of name, and keeps whichever order you left it in.
- **Opening items.** Click an item to open it beside the list. The next one you click takes its place; if you changed something in
  it, you are asked first whether to save it. To have two open at once, click the **+** after the tabs, open the Item List there, and
  click the other.
- **New Item** (the **+** above the list, or on the right-click menu) adds a row at the top of the list: type the item's
  name there and press Enter, then fill in the rest and click **Save** (the disk icon). The new item starts in the
  category of the row it was started from, or of the row selected at the time.
- **Right-click** an item for **Move to** (another category, or **No Category**), **Rename** (F2) and **Copy** (a new item
  like it, with "Copy" after its name). A move or a rename is saved at once; the bar under the list says what moved, with
  **Undo** to take it back. Categories themselves are added, renamed and deleted in **Settings → Categories**.

An item's tab has its **Name**, **Category** and **Inventory Type** at the top, with its units, its last supplier and when it was last saved beside them, and its tabs along the bottom. Above
them: **Export to Excel**, **Save** (Ctrl+S), **Undo** (Ctrl+Z), **Redo** (Ctrl+Y) and **Revert** (back to how it was last saved).

- **Name**: an item's own, and no two items share one, whatever their capitals.
- **Category**: select one, or type a name that is not one yet and leave the box: you are asked whether to add it (with the
  right to change Settings), and the item is filed in it. Cancel puts back the category it had.
- **Inventory Type**, as inFlow has it: **Stocked** (every item to start with) keeps its stock at its places, counted and
  transferred. **Non-stocked** is for what the business purchases for use and never counts on a shelf: LPG,
  cleaning supplies, office paper. It is still ordered on purchase orders and handed over on material transfers, but nothing of
  it is kept: it comes in with no sublocation and goes out with none, it is not on Reorder Stock or Low
  Stock, and no adjustment or opening stock brings any in. Change it at any time: what came in before keeps what it was,
  and stock an item still holds from when it was stocked stays until it is counted or adjusted away.
- **Details**:
  - **Units.** The **Standard Unit** is what its stock is counted in (kg). A **Purchasing Unit** (sack) and an **Issuing
    Unit** (tray) are optional; beside each, type how many standard units one is: 25 for a 25 kg sack. The **Counting Unit**
    is which of them you count it in on a count sheet; blank is the standard unit. The Purchased In
    figure says it back: sack (= 25 kg). Each unit's list shows a unit's name and its abbreviation in two columns. Select a
    unit by its name or its abbreviation, or type one the business does not keep yet and leave the box: you are asked for its
    name and its abbreviation (with the right to change Settings), and it is added and selected, as a new category is.
    Cancel puts back the unit the box had.
  - **Changing the Standard Unit** of a saved item asks how many of the new unit one of the old is: changing kg to g, type
    1000. The question shows what the item's figures become as you type (on hand 62.5 kg → 62,500 g, a sack 25 kg → 25,000
    g, the reorder point), and if the new unit is already one of the item's units it starts with the answer they give (0.04
    for a 25 kg sack). **OK** converts the form's factors, reorder figures, packs, a supplier's last price per kg and the
    net weight at once (the question shows them, and says the length, width and height are cleared), as one step Undo
    takes back; a converted price keeps the day it was priced on; **Cancel** leaves the unit as it was. Selecting the saved unit again puts the figures
    back without asking. If one of the item's figures would need more decimals in the new unit (a reorder point of 12.3456
    kg is 0.493824 sacks), the question says which in red and OK waits: select a unit it converts to exactly. **Save** then
    converts everything kept in the item's standard unit: its stock, its Movement History, and every form's lines, each posted
    line still showing the unit and quantity typed (1 sack stays 1 sack, now 25,000 g). A draft's line in the old unit
    takes the new one (30 kg becomes 30,000 g); an order's keeps it, as the supplier has it, and what comes against it is
    received in the new unit. A form someone has open with the item on it is refused at its next Save, so it is opened
    again with the new figures; a new stock transfer, wastage report or adjustment typed as the change was
    made says which line to type again. If one of the stock's or forms' quantities would need more than 4 decimals in the
    new unit (12.55 g is 0.01255 kg), Save says which and changes nothing.
  - **Reordering.** At or below the **Reorder Point** the item is due for reordering, and the **Reorder Quantity** is how
    much to order, both in the standard unit. **Preferred Supplier** is who to order from; the Last Supplier figure shows
    who it last came from.
  - **Storage**, under the units: a table of each **Location** and **Sublocation** it is at, with its
    **Stock Quantity** there in its standard unit, and empty rows under them to the table's foot (with more places than fit, the table scrolls by itself). Type a new quantity over one, select a
    place in an empty row and type how much is there (the next row opens once the one above has its location), or select a
    row and **Remove Line** to take that place's stock off (or type 0: a box left empty keeps what is there). **Save** saves the item and posts the changes as one adjustment
    (ADJ-2026-0001, "Changed on the item's Storage table"), which shows on the Movement History and in Stock Control's
    Adjustments like any other:
    - Each place lowered or raised changes by the difference, and a new one starts with what is typed.
    - Only the difference from what the table showed is posted, so a material transfer or a delivery made on another computer while you
      typed is not undone. The table follows stock until you type in it; after that it shows what it was read as until
      you save, revert or open the item again.
    - It takes Stock Control's Edit right besides Items'; without it the table only shows. A non-stocked item has none, and
      a change of the standard unit is saved before its quantities are.

    The table's Sublocation column shows only while Settings → Stock and Purchasing asks for it. Without it, stock already on
    a shelf stays there as its quantity changes, and pointing at the row's location names the shelf (two rows of one location
    are two shelves of it); what is put at another place goes where a delivery
    would: to the item's own sublocation at its default location, and to none anywhere else.

    The **Default Location** and its sublocation (a shelf, a bin) are where a delivery puts it away.
  - **Measurements** are of **one standard unit**: one tin, one tray, one roll. All are optional, and nothing in TinapayanMMS is
    calculated from them.
    - **Net Weight** is what is inside, without the tin or the wrapper, in g or kg. TinapayanRMS costs an ingredient by it, so a tin
      with its weight here is matched there without being asked how much one is. An item kept in kg or g needs none.
    - Selecting another **Standard Unit** for a saved item works the **Net Weight** out for one of it from its conversion (a
      case of 20 tins of 370 g weighs 7,400 g; a sack of a kg item, 25 kg) and clears the length, width and height, as a
      case is not the size of a tin. Selecting the saved unit again puts its own back. On a new item it clears them all.
    - **Length** does the same for tape and ribbon kept by the roll. **Width** and **Height** are for your own reference.
    - **Packaging counted by the piece needs none of them.** Make **piece** its standard unit, and the case, the ream or the tube its
      purchasing unit: 1 case = 600 pc.
  - **Active**: clear it for an item you do not keep any more. Items are never deleted.
- **Suppliers**: who it came from, each with their **Last Price**: what you paid for one, with any VAT in it. It is a table to read, and it
  fills itself: when the item is received on a purchase order (the order's Receive tab), its supplier is added if they are not there yet,
  and otherwise only their price is updated. If the order was *VAT Exclusive*, the VAT is added to the price here; if it was *VAT
  Inclusive* or *No VAT*, the price is as you typed it. It is before discount. The heading names the unit the price is for, *Last Price
  per sk*: the item's purchasing unit, or its standard unit if it has none. An order in another unit is calculated to it, and so are the
  prices here when you save the item with another purchasing unit. To put a price right, correct it on the order it came on, or import it
  (Settings → Import and Export, Supplier Catalogs). Taking a delivery off the Receive tab gives the price back to the delivery before
  it, or to the price you imported; with neither left, the supplier goes. Click a heading to sort, and **Export to Excel** at the top saves the table.
- **Movement History**, as inFlow's: a table of every movement of its stock, oldest first, with its date, what it was,
  the form that made it, where it went from and to, what came in, what went out, the balance after it and who posted it.
  A material transfer or a return to storage shows the department it went to or came back from. Click a purchase
  order's, a material transfer's or a return's number to open it.
  Empty rows fill the tab under the lines; nothing is typed here. Click a heading to sort by it, again to turn the order
  about, and once more for the order the movements came in; what is empty stays at the bottom. **Export to Excel** at the top
  saves it in the order shown. How much is at each place is the
  Details tab's **Storage** table.
- **Order History**, as inFlow's: a row for each line naming the item on a purchase order or a material transfer, oldest
  first, with the order's date and number, whether it is a purchase order or a material transfer, the supplier or
  department, its status (Open, Completed, Cancelled, Draft, Transferred…), the quantity and unit, and a purchase order's
  unit price, with any VAT in it, before discount. Click the number to open it. Purchase orders show only to someone with the
  right to see them, and material transfers likewise. It sorts and saves to Excel as Movement History does.

A unit, category, supplier or location an item uses cannot be deleted, and a location holding stock stays in use. An item's
standard unit changes only on the Items screen once it has stock or is on a form, as that is where its conversion is asked:
a file of items cannot change it then. If someone else saved the item while you had
changes in it, **Save** says so: close its tab without saving and open it again to see what they saved.

**One item for each brand.** Flour from two mills is two items, *All Purpose Flour, Swan* and *All Purpose Flour, Family*, each with
its own stock, suppliers and prices. TinapayanRMS can match several items to one of its raw materials and take their prices:
see **Connected Applications** in [Settings](#3-settings). To bring many in at once, fill in a file and use **Data** in Settings.

## 5. Suppliers

Choose **Supplier List** in the Menu, under **Purchasing**. The suppliers are listed down the left as a table, each with its
**Contact** (its contact person, or its phone); click one to see it, or **New Supplier** to add one; it asks first about changes you have not saved. A supplier has three
tabs along its foot: **Information**, **Supplier's Products** and **Order History**.

On **Information**, fill in what you know:

- **Name**, which no other supplier has. **Contact Person**, **Phone**, **Email**, **Address**.
- **TIN**: the supplier's tax identification number, printed on purchase orders. **Terms**, as the supplier says them:
  30 days, COD.
- **Lead Time**: how many days a delivery usually takes after the order. Reorder Stock counts with it.
- **Taxing Scheme**: what their purchase orders are taxed at to start with, *VAT* for a supplier registered for it. Leave
  it blank if they charge none: their orders start with No VAT, and you can still select one on an order.
- **Active**: clear it for a supplier you do not purchase from any more. It is never deleted, so its orders keep its name;
  select **Show inactive** to see it in the list again.

Click **Save**. If someone else saved the same supplier while you were typing, Save says so: click the supplier again
to see what they saved. Seeing suppliers needs the Suppliers right's View, and changing them its Edit.

**Supplier's Products** lists the items the supplier sells, each with its **Last Price**, the **Unit** the price is for, and the day it
came at that price. The price is what you paid, with any VAT in it, before discount. It fills itself: receiving an order from the supplier
adds any of its items they did not have yet, and updates the price of the others. An item received free, or with no price, is added
without one, and one that is there keeps its price. Correcting the price on an order that has come corrects it here. Click an item's name to open it.

**Order History** lists every purchase order placed to the supplier, oldest first: its date and number, its status, the day
the delivery was expected, how much of it has come and its total with discounts and tax. Click a number to open the order.
It needs the Purchase Orders right's View.

Click a heading in either to sort by it, and **Export to Excel**, beside **Save** at the top, to save the table.

## 6. Purchase Orders

Choose **Purchase Order List** in the Menu, under **Purchasing**. The orders are listed down the left in a table: **PO Number**,
**Status** (Open, Partly received, All received, Completed or Cancelled) and **Date Created**, which is the order's
**Date**, the newest first. Click a column's heading to put the table in its order, and again to turn it about; it stays
that way for next time. By Status, what is still open comes first. Point at an order's number to see its supplier, and at
its status to see how much of it has come ("40% received"), if it is partly received or was completed short. The search box
finds an order by anything in its row, or by its supplier. Click one to open it, or **+** for a new one.
In the Menu, **Unreceived** lists only the orders with goods still to come, and **Recent** those dated in the last 30 days.
Everything purchased from a supplier goes through an order: goods come in on its **Receive** tab, and go back to the
supplier on a return (section 8). What is purchased without one, at the market say, needs an order made for it first.
Nothing waits for an approval.

An order is laid out as inFlow's: its buttons along the top; under them its header, the supplier and when it is
expected on the left, and on the right its **Order #**, **Date**, **Status** and who raised it; then two tabs along its
foot, **Purchase** and **Receive**, from the moment it is opened. Purchase holds its lines, with the remarks and the
totals under them. Receive shows its table from the start, as Purchase's, with empty rows under the rows
typed: while nothing can be typed in them (a new order's, until it is saved; a cancelled order's) the empty rows are
greyed, and a line under the table says why. Each tab has a light: red while there is nothing on it, yellow while it is
under way (something received, or rows waiting), green when it is done (the Purchase tab once anything's ordered,
Receive once the order's completed).

- **A new order**: the **Supplier**, the day the delivery is **Expected**, and on the right the **Date** it is ordered, then its lines, typed straight into the table. Empty rows
  wait under the lines to the foot of the table, filled one after another as in inFlow: the row marked **+** takes the next line, and the row
  under it opens once that line has its **Item**, so no row is passed by. Clicking a row further down puts the cursor
  where the next line goes: in the marked row, or in the Item of a line still without one. With more
  lines than fit, the table scrolls by itself, an empty row always under the last line, and the totals stay in view.
  Save leaves the empty rows out. As in a spreadsheet, a row's list arrows show
  only on the row the pointer is over or you are typing in. Under the table, **Insert Line** (or the **Insert** key)
  puts a blank line in above the line selected, or at the bottom with none selected, ready to type its item; **Remove
  Line** takes the line selected off the order. Drag a line by its row header (the grip at its left) to another place,
  and it is saved in that order. Undo takes each back. A line inserted and left blank between two others is not passed
  by: Save asks for its item (*Line 2: select the item.*), so fill it in or remove it; one left blank at the bottom is
  left out.
  - **Item**: select it, and the line starts in its purchasing unit at the supplier's last price, or else the price it was
    last ordered at. An item can be on more than one line: a free one, or the same item at two prices.
    Its list is a table, as inFlow's: each item with its **Category**. Beside the list is more about the item
    **Enter** would take, or the one the pointer is over: what is on hand and on order, where it is reordered, and its
    last price (for one of its purchasing unit, from the order's supplier, or else as last ordered). **Open item**,
    at the foot of that, opens it on the Items screen; the order stays as it is typed.
    An item that is not there yet is added from the list's foot, **Add “…” as a new item**, or by pressing **Enter** on a
    name nothing matches: give its name and standard unit, and it is put on the line. Fill in the rest of it on the
    Items screen. Adding one takes the right to edit Items.
  - **Quantity**, **Unit** and **Unit Price**, as the supplier gives it: **VAT**, under the lines, says whether VAT is
    in it. Switching the unit works the price out for the new
    one (a sack at 1,250 is 50 a kilogram). A price shows the decimals it has, up to four (0.0528 a gram), as the
    printed order does.
  - **Discount**: type the number, and a list under the cell offers it both ways: **3 %**, a percentage of the price,
    or **3.00**, an amount off each unit. Click one, or move to it with **Down** and **Up** and press **Enter** or
    **Tab**; typing **%** after the number makes it a percentage, and **Escape** closes the list. The line keeps its
    kind until you select the other (an amount, to start with). The cell's arrow opens the list again. A line at 100% is
    given free.
  - **Amount**: the quantity times the price, less the discount.

  **Export to Excel** at the top saves the lines as they are typed, or what came while the Receive tab shows. Where one of these tables cannot be typed into (a cancelled order's lines, a
  completed order's Receive tab, a returned return's lines, or without the right to change them), it is text to read:
  click a heading to sort by it, again to turn the order about, and once more for the lines' own order, and Excel saves
  the order shown. A table you can type into keeps the order its lines are saved in.

  Under the lines, over the **Remarks**, **VAT** says what the order is charged and what its prices are:
  - **No VAT**: the supplier charges none.
  - **VAT 12% Inclusive**: VAT is in the prices already. The totals show how much of them it is, under **Total**, and do not add it.
  - **VAT 12% Exclusive**: the prices are without VAT, and it is added on top.

  The rate is a taxing scheme's (Settings → Taxing Schemes), and each scheme with one is offered both ways; two that read the
  same have their names after them. **✎** beside the box opens that page, to add one or change a rate, and what you have typed
  on the order stays.

  It is one for the whole order. Changing it leaves the prices you typed as they are. A price the order filled in by itself is
  calculated again for it, with any amount off it: the last price it comes from has any VAT in it, so one of 1,120 comes as 1,000 on a VAT Exclusive order at 12%.

  Selecting or switching the supplier brings their last prices to the lines the order filled in, and to those with no price. An item
  they have none for takes the price it was last ordered at from anyone, with any VAT in it too, or is left blank: type its price before you save, or 0 if it is free. Prices you typed, and lines already saved, stay as they are, and
  so do discounts: **Save** asks you to lower an amount off that is above the new price.

  Selecting the supplier puts the order on their taxing scheme, with the VAT in the prices or on top as their last order had it,
  or on No VAT if they have none. Switching the supplier does the same until the order is completed. The totals add it up:
  **Subtotal** (every line before discount), **Discount** (when there is one), *VAT 12%* on every line's amount when it is on
  top, and **Total**, with *Includes VAT 12%* under it when it is in the prices. **Save** numbers it
  (PO-2026-0001) and it is open: goods can come against it at once. The supplier's products (section 5) take its items and
  their prices as they are received. **Copy** starts a new order with the order's supplier and lines, dated today.
- **An order can be changed and saved again at every step but cancelled** (reopen a cancelled one first): open, partly received or completed. Its
  supplier, dates, VAT, prices, discounts and the rest change, and its lines too: add one, change a quantity,
  or change or **Remove** a line nothing has come against. A line goods have come in on
  keeps its item and unit, cannot be removed, and cannot be lowered below what came. A price or discount
  changed after goods came reprices what came on that line, at the new price after discount.
  Another supplier takes what this order brought in, and its items' last supplier when this
  order brought them in last. Until the order is completed it is also put on that supplier's Taxing Scheme, or on No VAT if they
  have none; a completed order keeps its own. Its date cannot be moved after the day its
  goods first came. Another supplier or a new price for what came changes what came in, so it takes the Receiving Edit
  right as well as Purchase Orders'. The supplier's last prices follow, on a completed order too, unless a later delivery has priced the item since. A
  completed order whose change leaves more to come (a line added, a
  quantity raised) is open again, **Partly received**, to receive the rest; one completed short whose change leaves
  nothing short reads completed. An open order is still completed only by Complete Order. Its tax is at its scheme's rate
  each time it is saved, until something is received or it is completed; then it keeps its rate until another VAT is
  selected, or comes with another supplier. Changed lines
  and the rows typed on its tabs are saved together by **Save**, the order's own changes first.
- **Receive** an open order's goods on its **Receive** tab. There is no receiving report of its own: what came in is
  rows on the order, under the order's number, and **Save** settles them into stock. It needs Receiving's Edit right.
  - The rows are typed as the Purchase tab's lines: empty rows wait under them, the next opening once the row above
    names its order line; **Insert Line** (or **Insert**) puts a blank row in above the row selected, **Remove Line**
    takes the row selected away, both right under the table, and a row is dragged by its row header to another place.
    Undo takes each back. A row inserted and left blank between two others is not passed by: Save asks for its order line
    (*Line 2: select the line of PO-2026-0001 it brings in.*); one left blank at the bottom is left out.
  - Each row is what came: the order's line it brings in, by its **Item** (one on several lines has each line's
    quantity and price after it, *Flour · 10 sack at 970.00*, to tell them apart), the **Quantity** and **Unit** (point at the
    quantity to see it in the item's standard unit), the **Location** and **Sublocation** it is put away in, the day it was **Received** and the
    **Supplier's SI/DR**, the number of their sales invoice or delivery receipt. A day still to come is refused by Save, which
    says which row has it (*Line 1: Flour cannot have been received on Jan 5, 2027: today is Dec 23, 2026.*); today is the day on the computer
    MMS Server runs on, so a save that refuses today's own date means this computer's clock is ahead: set it right.
    The Sublocation column shows only while Settings → Stock and Purchasing asks for it. A non-stocked item's row
    reads **Non-stocked** in its Sublocation, which cannot be typed in: it counts against the order and its price, but puts
    nothing into stock, so nothing of it goes back on a return either.
    **Auto Fill** adds a row for each of the order's lines with some still to come, all of what is left of it. A row
    starts at its item's **Default Location** (else yours, else the business's), and you can change it. A new row starts on the day and DR of
    the row above it, or today when there is none or its day is past tomorrow; selecting a row's order line fills in the rest.
  - **Save** puts what the rows say into stock, each row priced at its order line's price after discount, each on its own
    day: a row added brings its goods in, a row raised or lowered posts the difference, and **a row removed takes its
    goods back out**. What is already in stock is never rewritten: each correction is its own movement on the stock card.
    More than is still to come can come in: Save asks first, saying what is over ("More than was ordered: 1 sk of Flour
    (line 1)"), and the order line shows it ("5 of 4"). A row typed in half holds back the whole save, saying which row
    and what it needs; nothing of it goes in until it is finished or removed. The tab says how much of the order has come
    under the rows: "Received 40% of the order", and prints a slip for each day goods came on, headed with the order's
    number and the day's DR (click the day to preview its slip, to print or save as a PDF). Only what is saved is printed:
    while a row waits to be saved the tab offers no day, since its goods are not in stock yet.
  - **A row whose goods have gone back** on a return cannot be removed, nor lowered under what has gone back of it: Save
    names the return (RTN-2026-0001); reopen it and lower its line first. Once anything has gone back, the order keeps its
    supplier. Stock that has been transferred, used or moved on cannot be taken back either: Save says which item is short,
    and where.
  - **Receive Everything**, under the **Purchase** tab's totals, is for a delivery that came just as ordered: it asks first, then
    fills in everything still to come, each item into its **Default Location** (else yours, else the business's), today, saves it into stock and completes the order.
- **The order's own lines and the Receive tab are saved together by Save**, the order's changes first, then what came
  in. The Purchase Order Status report shows what went back of each order on returns to its supplier.
- **An order stays open until it is completed**, even once everything ordered has come (it reads **All received**), so
  more can still come on it. **Complete Order**, under the Receive tab's rows, completes it: it asks first, or, when some
  of it is still to come, asks why the rest will not be received. **Cancel Order**, under the Purchase tab's totals, cancels one nothing has come against. Either lets go of
  the rows typed and not yet saved; goods that came can still go back to the supplier on a return.
- **Reopen** a completed order, in the Purchase tab's bottom right corner, so goods can come against it again (it asks first, saying
  what stays). What came in stays received and in stock, and what went back stays gone: only the rest of the order is on
  order again, for Reorder Stock. The order reads **Partly received**, or open where nothing came, and its lines change
  again, those nothing came against **Remove**d among them. To take a delivery back out, take its row off the Receive
  tab and save.
- **Reopen** a cancelled order too, the same way, as in inFlow: it asks first, then the order is open again as it was
  before it was cancelled, with its number, its lines and the rest; why it was cancelled goes. It changes again, and goods
  can come against it.
- **An administrator can Delete any order nothing has come in on**, open or cancelled, with the rows typed on its Receive tab.
  Its number is not used again. Once anything has come in on it, it is kept: complete it or cancel it instead.

**Reorder Stock** (in the Menu under Purchasing, or the calculator above the list) lists the items due: what is on hand plus what is on order is at or below their reorder point. Each shows how much to order, in its purchasing unit, from its preferred supplier (or the last
one it came from) at their last price, or else the price it was last ordered at, with any VAT in it. Change a quantity, clear what to leave, and click **Make Purchase Orders**: an
order for each supplier is saved, numbered and open, and opens in a tab of its own. You can leave the screen and come back: what you cleared stays cleared and the quantities you typed stay. Without the right to change Purchase Orders, the list is only to read. Its prices are as that supplier's orders have them: 1,120 here is 1,000 on a VAT Exclusive order at 12%. An item with no price known is not ordered: it is named, and no
order is made until you clear it. Order it on a new purchase order, where you can type its price.

## 7. Material Transfers

A department (production, the store, the kitchen, packaging, utilities) takes materials from the warehouse on its paper
slip. The warehouse types the slip in as a **material transfer**, as simply as goods are received on an order: nothing
waits for an approval. Choose **Material Transfers** in the Menu, under **Inventory**. They are listed in a table, sorted and searched
as Purchase Orders' is (section 6): **Number**, **Status** (**Draft**, never transferred or reopened, or **Transferred**)
and **Date**, the slip's. Point at a number to see its department; the search finds both. Click one to open
it, or **+** for a new one.

- **A new transfer**: the **Department** on the slip (from Settings → Departments: type a name that is not one yet and
  leave the box to be asked whether to add it, with the right to change Settings), the
  **Date** on the slip, which all its lines go on, the **Default Location** new lines are taken from (your own default location to start with, else the
  business's) and who took the materials (**Received By**). Then its lines, typed straight into the table as an order's
  Receive tab is: empty rows wait under them to the foot of the table, the next opening once the row above has its
  item. **Insert Line** (or the **Insert** key) puts a blank row in above the one selected, **Remove Line** takes the row selected
  away, and a row is dragged by its row header. A row left blank between two others is not passed by: Save asks for its
  item. With more lines than fit, the table scrolls by itself. **Export to Excel** at
  the top saves the lines.
  - **Item**: select it, and the line starts in its issuing unit (a bag, say); switch the **Unit** to another of its units
    if you like, and type the **Quantity**.
  - **Location**: where it is taken from, each place listed with what is there now (*Warehouse/A1 · 80 kg*). It starts at the
    place in the transfer's Default Location with the most of it, else the item's default place, else wherever there is most.
  - **Unit Cost** and **Amount** fill in by themselves: the last price paid for the item, VAT-inclusive, in the line's unit, and what the
    quantity comes to at it. **Total Cost**, above, adds the lines up. An item with no price yet (none has come in on a purchase order with
    one, nor been imported) has no cost: the total leaves it out and is marked *; point at it to see how many lines.
  - A non-stocked item's line is kept for the record and takes nothing from stock.
- **Save** keeps it as a draft and numbers it (MT-2026-0001), by its date's year. Nothing leaves stock until Transfer.
  **Delete** deletes a draft never transferred.
- **Transfer** saves it, takes every line out of stock at its place for the department, and locks it: every field and
  row is read-only, its empty rows greyed; click a heading to sort the lines by it. More than a place has is refused, saying which item and where (unless the
  business allows negative stock). Its costs stay as they are from then on,
  whatever is paid later; one transferred before costs were kept has none.
- **Reopen** (asks first) unlocks a transferred one to correct it: its stock stays as it is. Change a quantity, a place or
  a unit, add a line or remove one, then **Transfer** again: only the difference moves. A line lowered or removed from
  returns stock, a line raised takes more, and a line moved to another place moves its stock there. A line removed from
  is listed under the table until Transfer undoes it. A line cannot be lowered under what has come back of it on a return to storage: Transfer
  names the return.
- **Print** previews its slip, to print or save as a PDF.

## 8. Returns

What goes back, to a supplier or to the shelf, is a **return**. Choose **Returns** in the Menu, under **Inventory**; they are
listed in a table, sorted and searched as Purchase Orders' is (section 6): **Number**, **Status** (Draft or Returned) and
**Date**. Point at a number to see who it is for, which way it goes and its reference; the search finds them all.

- **A new return**: **Return To**, **Supplier** or **Storage**, then the **Supplier** the goods are returned to, or the
  **Department** the materials are returned from. Then the **Date** and a **Reference** (the supplier's return slip, or the
  department's). Which way it goes, and who it is for, are selected before its lines, and stay once it has moved stock.
- Its lines are typed straight into the table, as a transfer's are. Each takes back:
  - **To Supplier**: a **Received** line, something that came in on one of the supplier's purchase orders, listed with
    the order's number, the item, the place it went into, and how much of it is left to send back
    (*PO-2026-0001 · Flour · Warehouse/A1 · 50 of 75 kg left*).
  - **To Storage**: a **Transferred** line, something on one of the department's material transfers, listed with the
    transfer's number, the item, the place it left, and how much is left to bring back.

  Selecting one starts the row at that place with all that is left of it. Change the **Quantity** (in the item's standard
  unit), the **Location** it leaves from or comes back to, the **Date** and the **Reason**.
- **Save** keeps it as a draft and numbers it (RTN-2026-0001), one series for both ways. Nothing moves until Return.
  **Delete** deletes a draft never returned.
- **Return** saves it, moves its lines and locks it: to a supplier, the goods leave stock, and the purchase order counts
  them as gone back; to storage, the materials come back into stock at their place. More than came on the line, less
  what other returns took, is refused, and so is more than a place has to send back.
- **Reopen** (asks first) unlocks a returned one; change it and **Return** again, and only the difference moves, as a
  transfer's does.
- **Export to Excel** at the top saves its lines; once it is returned, a click on a heading sorts them, as on a
  purchase order.
- **Print** previews its slip.

## 9. Stock Control

Stock control is four screens, in the Menu under **Inventory** and a click apart by the buttons above each list:
**Wastage**, **Adjustments**, **Count Sheets** and **Transfers**. Each lists its forms in a table, sorted and searched as
Purchase Orders' is (section 6): **Number** (a dash while a draft has none yet), **Status** and **Date**. Point at a number to
see who made a wastage report or an adjustment, or a count sheet's or a transfer's remarks. Click one to open it, or **+**
for a new one. Every change to stock here is in the item's standard unit (kg, say).

The lines of all four are typed straight into the table, as a purchase order's are
(section 6): empty rows wait under them to the foot of the card, the next opening once the row above has its item.
**Insert Line** (or the **Insert** key) puts a blank row in above the one selected, **Remove Line** takes the row selected away,
and a row is dragged by its row header to another place. A row left blank between two others is not passed by: Save asks for
its item. **Export to Excel** at the top saves the lines. Once a form is posted, a click on a heading
sorts its lines.

- **Wastage** records stock that is spoiled, spilled or past its date. For each line, select the item, then the place it is
  at (each shows how much is there), type how much was wasted, and select why: Expired, Damaged, Spoiled, Spilled,
  Pests or Other. **Save** keeps it as a draft. **Post** numbers it (WR-2026-0001) and the wasted stock leaves at once; it
  cannot change after.
- **Adjustments** set the quantity at a place right. Select the item and the **Place** it is at, then type the **New Qty**
  or the **Difference** (each fills the other in). For stock found at a place the item is not at yet, or opening stock,
  leave the Place empty and select its **Location** and **Shelf** instead. It is saved and
  posted (ADJ-2026-0001) as wastage is. Once posted, **On Hand** and **New Qty** stay as they were then, on the form and its
  printout, whatever comes or goes after.
- **Count Sheets** count what is on the shelves. Select a **Location** and press **Add by Location**: every item there comes in, with
  how much the system holds of it (**Expected**). Do it again for another location, or type a line in the table: select the item, then its
  place. Type each line's **Counted** as you count; the **Difference** shows beside it. An item is on one line for each place it is at.
  **Save** numbers the sheet (CS-2026-0001), and you can go on with it later, adding and removing lines until it is completed.
  An item with a **Counting Unit** has two boxes: type the full sacks in **Counted** (3) and what is left in opened ones in
  **Loose**, in the standard unit (7.5 kg); **Total** adds them up (82.5 kg). Leave **Loose** empty if none is open. The sack is the size
  it was as the line was added. **Expected** stays as it was then too, so transfers and returns may go on while you count: only the difference
  from that moment is applied. To count against what is there now, remove the line and add it again. **Complete** applies each counted line's
  difference; a line left blank changes nothing. **Date Completed** is the day the count was finished: type it if that was not today, from
  the **Counted** date to today, before you press **Complete**, which asks with the day it
  will be. Left blank, it is the day you press it. Stock itself changes as you press Complete
  (**Posted**), and the Stock Card has it then. **Cancel Count** drops a sheet that will not be finished.
  A completed sheet is locked. **Reopen** it to correct a count, or to add or remove lines: stock stays as it is until you press
  **Complete** again, which posts only what changed. A line you remove gets its stock back. A line added to a reopened sheet expects what
  would be there had the sheet posted nothing. **Cancel Count** on a reopened sheet puts back all it posted. A cancelled sheet can be reopened too.
- **Transfers** move stock from one place to another. Select **From** and **To** at the top (and a shelf, if you like),
  then **Add by Location** to bring every item at the From place, or add lines one at a time. Type how much of each moves.
  **Post** numbers it (ST-2026-0001) and moves it at once.

A posted form never changes, but for a count sheet, which is reopened: correct one with another form. Nothing may leave stock beyond what a place holds (unless
the business allows negative stock); the refusal says which item, where, and how much is there.

## 10. Reports

Open a report from the Menu, under **Reports**; Stock on Hand and Stock Card are under **Inventory** too. Each opens in a
tab of its own along the top. A report is calculated from every movement of stock, so one as of an earlier day shows the stock as it was then.

Click a heading to sort by it, again to turn the order about, and once more to put the rows back. The funnel in a heading
filters: select the values to show, or type in its search and press Enter to show only the rows with that text there, any
that come later included. A filled funnel marks a column that is filtered; **All** in its list shows every row again. The
order and the filters are as you left them the next time you open the report. **Excel** and **CSV** save the table as it is
shown, in its order and with its filters, and **Print** prints it so. Click an item's name, or double-click its row, to open
the item; in Purchase Order Status, that is the order's number, and it opens the order.

- **Stock on Hand**: every item at every place at the end of the day selected under **As of**, in the item's standard unit,
  and as you would count it on the shelf (**In Counting Unit**): 50 sack + 0.5 kg. That is empty for an item with no **Counting Unit**.
- **Stock Card**: select an item and two days. Every movement between them, with the balance after each, and the balance
  before the first day (**Opening**) and after the last (**Closing**). A transfer moves stock within the warehouse, so the
  balance stays as it was.
- **Consumption per Department**: what each department took of each item between two days: what was transferred to it,
  less what came back to storage.
- **Low Stock**: the items at or below their reorder point, with what is on order. Purchase Orders' **Reorder Stock** makes
  the orders.
- **Purchase Order Status**: every line of every open order, whenever it was ordered, and of the completed and cancelled
  ones ordered between two days, the last 30 to start with: the day it was ordered (**Date**), ordered, received, what of it went back to the supplier on
  returns (Return), and still to come while it is on order. For older orders, change **From** first: Excel, CSV and
  Print take what is shown.

## 11. Installing and updating

Your administrator installs TinapayanMMS on each computer with its setup, `TinapayanMMS-Setup-1.0.<n>.exe`. It is one file that
runs in a terminal window, saying each step as it does it. Windows asks for an administrator as it starts. It installs
whatever the computer lacks, downloading it: the .NET 11 runtimes, Microsoft Edge WebView2, and on the server's computer PostgreSQL
19 with pgAdmin. `TinapayanMMS-Setup-1.0.<n>-Offline.exe` carries all of them, for a computer with no internet. Setup is not
signed yet, so Windows may warn before its first run on a computer: choose **More info**, then **Run anyway**.

**If anything fails, setup restores everything.** A failure, Ctrl+C, the window closed, or the computer losing power
part-way: TinapayanMMS goes back to how it was before setup started, the business's data included, and the screen says
`TinapayanMMS is as it was`. After a power cut, Windows finishes restoring it as it starts, and so does the next
setup. What setup installed before TinapayanMMS (.NET, PostgreSQL) stays, so a second try does not download it again.

- **The server's computer first** (the office computer, which keeps the business's data): answer **The server's computer**. Setup lists what
  it will do, then installs PostgreSQL 19 with a postgres password it makes, the application and MMS Server, which starts as a
  Windows service with the computer. At the end it shows the address the other computers use and the certificate's fingerprint (the
  application shows it in **Settings → Server Certificate** too), and offers to show the postgres password, for pgAdmin. That password is
  kept on the computer for its administrators alone (`%ProgramData%\Tinapayan\Postgres\pgpass.conf`), so no setup of the business's
  applications asks for it again. Where PostgreSQL 19 was installed before, by another person, setup asks for its postgres password
  once, and checks it there and then. PostgreSQL is on port 5432, its own, as TinapayanRMS has it: where the PostgreSQL
  19 there listens on another port, or something else already has 5432, setup says so and changes nothing. If Windows
  takes the computer's network for a Public one, setup says so: set it to Private in **Settings → Network & internet**, or the
  other computers cannot reach MMS Server.
- **Then each workstation**: answer **A workstation**. Setup looks for MMS Server on the business's network and offers the
  one it finds; or type the server's computer's name (office-pc). It shows the server's certificate fingerprint: compare it
  with the server's computer's, and answer yes to trust it, so the application connects without asking (otherwise the application shows it the
  first time it connects, §2). The application goes in Program Files, with shortcuts in the Start menu and on the Desktop for
  every Windows user.
- **An update** is the newer setup, run the same way: it keeps the computer as it was (its role and the server's address)
  and asks nothing but to go ahead. Have everyone save what they are typing, then update the server's computer, and every
  workstation the same day: MMS Server works only with an application of its own version, so a workstation saves nothing more, and
  nobody can sign in on it, until it is updated too (§2). On the server's computer, MMS Server backs the data up before it brings
  it up to the new version. Where MMS still has a database to itself (*tinapayanmms*), setup says so and moves the data into
  *tinapayan*, the one database the business's applications share, each in a part of its own that the others cannot open: it counts every
  table's rows before and after, and restores everything if they differ. The old database stays on the computer, kept only to be read.
  That once, setup asks for the *postgres* password if no setup on the computer keeps it yet. It updates a TinapayanMMS the older installer (`TinapayanMMS-1.0.<n>-x64.msi`) installed, too.
- **Setup run again**, or **Modify** in **Settings → Apps**, offers to make a workstation the server's computer, to stop
  being the server's computer (the business's data stays), to change the server's address, to repair TinapayanMMS, or to
  uninstall it.
- **Uninstalling** removes the application, and MMS Server on the server's computer. PostgreSQL, pgAdmin, .NET and the business's data
  stay, so installing again later asks for nothing.
- **Several of the business's applications at once**: `TinapayanSystems-Setup-1.0.<n>.exe` is one file with all four. It shows which the
  computer has, with those to update chosen already (all of them on a computer with none): **Up** and **Down** move, **Space** chooses
  or leaves out, **Enter** goes on. It asks once where the business's data is, then runs each application's own setup in turn, which
  asks only what is left. The computer that holds the data is the server's computer. An application that fails is restored to its previous state and those
  done before it stay: run the file again for the rest.
- **For IT**: `TinapayanMMS-Setup-1.0.<n>.exe --server --yes`, or `--workstation office-pc --fingerprint <fingerprint>
  --yes`, installs asking nothing; `--layout <folder>` copies setup and every prerequisite into a folder for a computer with no
  internet; `--help` lists them all. Exit codes: 0 done, 1602 cancelled, 1603 failed (and restored). Each run's log is
  in `%ProgramData%\TinapayanMMS\Setup\Logs`.
- **If MMS Server does not start**, setup says why as it restores everything. At any other time, its log says: a file a day
  in `%ProgramData%\TinapayanMMS\Server\logs` on the server's computer, which only that computer's administrators can open.
- **If an update fails after it is done**, `Undo-Update.ps1` (in the Scripts folder, on the server's computer, as an
  administrator) restores the data to its state before the update and keeps the updated data aside. If that update was the one that
  moved the data into *tinapayan*, MMS Server goes back to the database it had before. With `-Setup <older
  setup>` it installs the older version too, or with `-Msi <older installer>` for a version from before setup. Every
  workstation updated since then has to go back as well, as MMS Server refuses a newer application: uninstall TinapayanMMS there and run
  the older setup. The application there says to run the newer setup on the server's computer, which would only repeat the update.
