# TinapayanSMS — User Manual

TinapayanSMS is Tinapayan Festival Bakeshoppe's sales order application. It keeps the business's **customers**, with the prices each one pays, its **products**, and the **sales orders** taken for them, with VAT, discounts, the Senior Citizen and PWD discount and the withholding tax calculated as Philippine rules have them. Its **reports** total the sales by day, customer and product. A confirmed order goes on to Production in **TinapayanBMS**, which takes it into its Order Register over the business's network.

## Contents

1. [Key ideas](#1-key-ideas)
2. [Getting around the application](#2-getting-around-the-application)
3. [First-time setup](#3-first-time-setup)
4. [Settings](#4-settings)
5. [Customers](#5-customers)
6. [Products](#6-products)
7. [Sales Orders](#7-sales-orders)
8. [How an order is calculated](#8-how-an-order-is-calculated)
9. [Reports](#9-reports)
10. [Sending orders to TinapayanBMS](#10-sending-orders-to-tinapayanbms)
11. [Vim keys](#11-vim-keys)
12. [Troubleshooting](#12-troubleshooting)

---

## 1. Key ideas

- **Customer**: a business or a person the business sells to. A customer carries what every order of theirs starts with: how VAT applies to them, the withholding tax they deduct, their payment terms, their address, and, for a Senior Citizen or a person with a disability, their card. A customer can have **their own prices** for some products.
- **Product**: something the business sells, with its list price **including VAT** (12%) when it is VATable. A product Production makes names its **TinapayanRMS product**, so TinapayanBMS knows what to make.
- **Sales order (SO)**: what a customer ordered, for a day. It is a **draft** until it is **confirmed**; confirming gives it its number, *SO-2026-0001*, fixes it, and sends it on to Production. A confirmed order is later **completed** (collected or delivered) or **cancelled** (with the reason, and kept on record).
- **Every figure is to the centavo**, each line calculated on its own and the order's totals their sums, so the lines always add up to the totals.
- **Dates are month first**, mm/dd/yyyy, until **Settings → Sales and Dates → Date Format** says otherwise: *12/08/2026* is December 8, 2026. Type them that way into a date box too. A time follows as *9:12 AM*.

## 2. Getting around the application

### The main window

- **The window** opens in the middle of the screen the mouse pointer is on. Only one copy of TinapayanSMS opens on the computer at a time: opening it again brings the window that is open to the front.
- **The title bar**, along the top, has the business's name on the left. On the right are **Find**, **Lock**, **Back** and **Forward**, then **Minimize**, **Maximize** and **Close**. Drag it by any empty part to move the window, and double-click it to make the window fill the screen.
- **The activity bar**, the strip of icons down the left edge, opens the screens: **Sales Orders**, **Customers**, **Products** and **Reports**, and **Settings** (the gear) at the bottom, which opens over the screen you are on (see [Settings](#4-settings)). The screen you are on has its icon in teal, with a teal line beside it. Hold the pointer over an icon to see its name. TinapayanSMS opens on **Sales Orders**.
- **Back and Forward** (the arrows at the top right, or **Alt+Left** and **Alt+Right**) move between the screens and records you have shown, like a web browser.
- **Find** (the magnifier, or **Ctrl+K** from anywhere) looks up a customer or product by name or code, or a sales order by its number or customer, and opens it on its screen. Every word you type has to be in the name, in any order. **Up** and **Down** select one, **Enter** opens it, **Esc** closes Find.
- **Closing the window** closes the application, asking first about any tab with changes you have not saved.

### Lists and tabs

Customers, Products and Sales Orders each show a **list** on the left, in folders, and the record you select in a **tab** on the right.

- **Click** a record to show it in the *preview* tab, which the next click reuses. **Double-click** it, or change something in it, to keep its tab open.
- **New** (the + over the list) opens a new record in a tab of its own.
- **Save** (**Ctrl+S**) saves the tab showing. **Undo** (**Ctrl+Z**) and **Redo** (**Ctrl+Y**) take back and restore changes in that tab, each tab its own.
- A tab with changes not yet saved shows a dot. Closing it asks first.
- **Search**, over the list, narrows it to the records whose name has every word typed.
- An empty box is blank: its label beside it says what goes in it, and many say more when you hold the pointer over them. A table with no lines yet is blank too, its empty row ready to type into.
- If someone saved the same record on another computer after you opened it, your Save is refused and says so: your changes stay on the screen. Note them, close the tab, open it again, and make them again.

### Signing in and locking

The application has one password, for everyone who uses it.

- **When the application opens** it asks for the password before it shows anything else. The very first time it asks you to **set** one: type it in both boxes, at least 6 characters.
- **Lock** (the padlock at the top right) covers the window with the password box at once. Everything stays as you left it underneath, unsaved changes included.
- **The window locks itself** after 15 minutes without a key press, click or mouse movement. Change the time, or turn it off, in [Settings → Password and Lock](#password-and-lock).
- After five wrong passwords in a row, the next try has to wait 30 seconds.

### What an update does

The first time a new version opens, it takes a backup (listed in **Settings → Backups** as **Before update**), then brings the data up to the new version, in a few seconds. If several computers share the data, update them all: a computer still on the older version will not open on data a newer one updated, and says so.

## 3. First-time setup

1. **Install TinapayanSMS** with its setup, on the computer that holds the data first ([Install TinapayanSMS with its setup](#install-tinapayansms-with-its-setup), below). It sets PostgreSQL up too.
2. **Open TinapayanSMS** and set the application's password.
3. **Check the rates** in **Settings → Sales and Dates**: VAT 12% and the Senior Citizen and PWD discount 20%, unless the law changes.
4. **Add the products** on the **Products** screen, then **the customers** on the **Customers** screen, with the prices that differ from the list.
5. **More than one computer?** All of them share one database: see [Use TinapayanSMS on several computers](#use-tinapayansms-on-several-computers).
6. **Sending the orders to Production**: see [Sending orders to TinapayanBMS](#10-sending-orders-to-tinapayanbms).

### Install TinapayanSMS with its setup

Your system administrator installs TinapayanSMS with its setup, a file named like `TinapayanSMS-Setup-1.0.80.exe`, the same kind as the business's other applications'. It runs in a terminal window and says each step as it does it. It puts TinapayanSMS in `C:\Program Files\TinapayanSMS` for every Windows user, with shortcuts in the Start menu and on the Desktop, and installs whatever the computer lacks, downloading it: Microsoft Edge WebView2, the .NET 11 Runtime, the ASP.NET Core Runtime 11 on the computer that runs the Sales Order API and PostgreSQL 19 with pgAdmin. `…-Offline.exe` carries them all, for a computer with no internet. Windows asks for an administrator as it starts, and may warn, as setup is not signed yet: choose **More info**, then **Run anyway**.

**If anything fails, setup restores everything**: a failure, Ctrl+C, the window closed or the power cut part-way. TinapayanSMS is then as it was before setup started, its data included, and the screen says so.

1. Close TinapayanSMS if it is open, for every Windows user of the computer.
2. Open the setup file. It asks:
   - **where the database is**: on this computer; on this computer, with the business's other computers let in to use it; or on another computer (see [Use TinapayanSMS on several computers](#use-tinapayansms-on-several-computers));
   - the **database's name**: press Enter to take **tinapayan**, the one database the business's applications share, each in a part of its own that the others cannot open;
   - whether this computer runs the **Sales Order API**: answer **y** only on the computer that holds the database, if TinapayanBMS is to take the orders (see [Sending orders to TinapayanBMS](#10-sending-orders-to-tinapayanbms));
   - the password of PostgreSQL's *postgres* account, only where someone else installed PostgreSQL on this computer and no setup has kept it yet. It is kept for the computer's administrators alone.
3. Setup lists what it will do. Answer **y** to go ahead. At the end it offers to open the application.

**To update**, run the newer setup the same way. It keeps the database and the Sales Order API, its key with it, as they were, backs the data up first (**Before update** in **Settings → Backups**), and will not install over a newer version. It also updates a TinapayanSMS the older installer (`TinapayanSMS-1.0.<n>-x64.msi`) installed. The first time, it moves the data from the database TinapayanSMS had to itself (*tinapayansms*) into *tinapayan*: it counts every table's rows before and after, and restores everything if they differ. The old database stays on the computer, kept only to be read.

**Setup run again**, or **Modify** for **TinapayanSMS** in **Settings > Apps > Installed apps**, offers to add the Sales Order API to this computer or remove it, to let the business's other computers use the database or keep them out, to repair TinapayanSMS, or to uninstall it. Uninstalling keeps PostgreSQL, the data, its backups and the Sales Order API's key, so installing again carries on where it left off.

**To install or update several of the business's applications at once**, your system administrator can run `TinapayanSystems-Setup-1.0.<n>.exe` instead: one file with all four. It shows which of them the computer has, with those to update chosen already (all of them on a computer with none). Move with **Up** and **Down**, choose or leave out with **Space**, and go on with **Enter**. It asks once where the business's data is, then runs each application's own setup in turn, which asks only what is left, such as whether the computer runs an application's API. An application that fails is restored to its previous state and those done before it stay: run the file again for the rest. Each application is still changed or uninstalled by itself, in **Settings > Apps > Installed apps**.

**For IT**, setup asks nothing with `--yes`: `TinapayanSMS-Setup-1.0.80.exe --yes --sales-order-api` (or `--no-sales-order-api`) installs or updates, and `--help` lists the rest (`--database`, `--postgres-password`, `--other-pcs`, `--server`, `--database-password`, `--repair`, `--uninstall`, `--layout`). It ends with 0 when it is done, 3010 when Windows requires a restart too, 1602 when it was stopped, and 1603 when it failed and restored everything. Its logs are in `C:\ProgramData\TinapayanSMS\Setup\Logs`.

**To remove TinapayanSMS and its data**, after a trial, say, run this in PowerShell as an administrator: `powershell -ExecutionPolicy Bypass -File "C:\Program Files\TinapayanSMS\Scripts\Remove-TinapayanSMS.ps1" -Database tinapayan`. It lists what it will delete and asks you to type the database's name. Only TinapayanSMS's part of the shared database goes: the other applications' data stays.

### Use TinapayanSMS on several computers

One computer holds the database: leave it on while the others use TinapayanSMS. They have to be on the same network, which Windows on that computer has as **Private** (**Settings > Network & internet**). What passes between them is encrypted.

1. **On the computer that holds the database**, choose to allow the business's other computers to use it as you install TinapayanSMS. If it is installed already, run setup again and choose **Allow the business's other computers to use its database**. At the end, setup says the computer's name and offers to show the application's **password for the database**.
2. **On each other computer**, run the same setup and answer that the database is on another computer. Type that computer's name, press Enter for the database's name, and paste the password. Setup tries them before it changes anything.
3. Open TinapayanSMS and sign in with the application's own password: it is the same on every computer.

**To update them**, close TinapayanSMS on every computer, update the computer that holds the database first, then each of the others. Another Windows user of such a computer is asked for the password for the database the first time they open TinapayanSMS.

### Go back from an update that failed

Close TinapayanSMS on every computer. On the computer that holds the database, in PowerShell **as an administrator**, run `powershell -ExecutionPolicy Bypass -File "C:\Program Files\TinapayanSMS\Scripts\Undo-Update.ps1" -Setup <the older setup>` (or `-Msi <the older installer>`). It restores the data as it was just before the update, keeps the updated data aside under a name it shows, and installs the older version. On each other computer, uninstall TinapayanSMS and run the older setup before anyone opens it there.

## 4. Settings

The gear at the bottom of the activity bar opens **Settings** in a window of its own over the screen you are on, which stays as you left it, changes not yet saved included. Its pages are listed down its left in groups, the same ones in TinapayanRMS and TinapayanMMS: **Business** (Sales and Dates, Printing), **Lists** (Product Categories), **Personal** (Keyboard) and **System** (Password and Lock, Backups, About). It opens on **Sales and Dates**, and a click on another page shows it.

**Find a page** by typing in **Search settings**, above the list: a page's name, or anything on it (*VAT*, say). What was found shows under the page's name, and **Enter** opens the first.

Each page has its name at its top and, at the right, who it is for: **Everyone in the business** (kept with the business's data, the same on every computer), **Only you, on this computer**, or **This computer**.

**Save and Discard** are at the foot of a page, and can be pressed once something on it has changed. **Save** (**Ctrl+S**) keeps every change on the page; **Discard** restores the page as last saved. Leaving a page with changes you have not saved, for another page, by closing Settings, by going to another screen or by closing the application, asks first: **Yes** saves them, **No** discards them, and **Cancel** stays on the page.

Close Settings with its **✕** at the top right. **Esc** does not close it, so a stray press while you type does nothing. Going to another screen closes it too.

While **Backups** is at work, Settings stays open on that page until it is done, as it may have something to ask. As Settings closes, the screen under it reads again what you changed. Locking the window covers Settings with the rest, and the password restores it.

### Sales and Dates

- **VAT Rate %**: the VAT in the price of a VATable product, 12% by default.
- **SC/PWD Discount %**: a Senior Citizen's or PWD's discount, 20% by default.

A new sales order starts with these. An order keeps the rates it was made with, so changing them here changes no order already saved. Press **Save**.

- **Date Format**: how every screen, printout and Excel export shows a date, for the whole business: *12/08/2026* (mm/dd/yyyy, the first), *08/12/2026* (dd/mm/yyyy), *2026-12-08*, *Dec 8, 2026*, *8 Dec 2026* or *Tue 12/08/2026*. It is saved as soon as it is selected, with no **Save**, and this computer shows it at once; the others follow the next time they open Sales Orders or start TinapayanSMS. Type a date into a date box in the same order; single digits will do (*1/5/2027*), and so will a date without its weekday.

### Printing

The paper, orientation and margins printouts use, and the business's name, address, logo and note printed on each: a sales order and its slip (see [Printing an order](#printing-an-order)). Choose the same paper in the print window when you print.

### Product Categories

The categories the Products list files products in, each with the **Code Format** a new product in it takes its code from. Type straight into the table: into any cell to change it, or into the empty row at the foot to add a category. Then press **Save**, which saves every change at once.

- **Code Format**: the pattern of the codes, with a run of **#** where the number goes. *BRD-####* gives the first bread *BRD-0001*, the next *BRD-0002*, and so on: each new product takes the number after the highest code already in that form, padded to as many digits as there are #. Text after the #s is kept too (*####-B* gives *0001-B*). Leave it blank to type the category's codes yourself.
- **Renaming** a category renames it on its products too.
- **Remove** takes the selected category out; **Save** asks first, then deletes it, and its products are left uncategorized. **Discard** puts the table back as last saved.

A category is also added from a product's **Category** picker (below), and every category a product was already in is here after the update.

### Keyboard

Select **Vim keys** to move round the application and run its commands from the keyboard (see [Vim keys](#11-vim-keys)).

### Password and Lock

- **Password**: type the **Current Password**, then the new one twice, and press **Change Password**.
- **Auto-Lock**: **Lock After (Minutes)**, 1 to 240, or **0** to lock only when you press **Lock**. Press **Save**, at the foot of the page.

### Backups

Backups of all of the application's data: the customers, the products, every sales order, the settings and the password.

- The backups are kept in *C:\ProgramData\TinapayanSMS\Backups*. **Open Folder** shows it. Only the Windows user who uses TinapayanSMS on this computer (and its administrators) can open the folder: a backup holds all the data. If the application says the folder belongs to another Windows user, ask your system administrator to make you the folder's owner, or to delete it after copying out any backups worth keeping, so the application makes it again for you. After an update, open the application first as the Windows user who uses it: bringing the data up to the new version needs a backup, which no other Windows user can take.
- **Automatic** backups are taken each day while the application is open; the newest 14 are kept. **Also Copy To** copies each one to a second folder too, such as a USB stick or a OneDrive folder: until it is set, a reminder across the top of every screen says the backups are on this computer only, and its **Choose a Folder** opens this page.
- Once a week the application proves the newest backup it took itself (never a file put in the folder manually, or changed since) by restoring it into a scratch copy and counting the customers, products and sales orders in it. **Last Proved** says when.
- **Back Up Now** takes one at once. **Copy To…** saves a copy of the one selected where you choose. **Restore** restores the one selected in place of all the data, after a safety backup (**Before restore**). **Restore from File…** restores a backup file from elsewhere.

### About

Which version this is, what it runs on, and what it is connected to: the first things to look at when the application works on one computer and not on another.

- **TinapayanSMS**: its **Version** (*1.0.800 (commit 6c89b34)*, say), this **Computer**'s name, the versions of **Windows**, **.NET** and **WebView2** it runs on, and the **Folder** it is installed in and the one its **Logs** are in.
- **Database**: its **Name**, the application's **Section** of it, the **Server** (the computer PostgreSQL is on, and its port), where the **Backups** are, and the **PostgreSQL** version.

If the database cannot be reached, its card says so in amber, and the rest still shows. **Copy** puts all of it on the clipboard, to paste into a message when you ask for help: there is no password or key in it.

## 5. Customers

The list shows the customers in folders by kind (**Business**, **Individual**), with their code.

- **Code** and **Name**: each unique. The code is your own short one: a new customer starts with the next after the highest, *C-0002* after *C-0001*.
- **Kind**: **Business** or **Individual**.
- **TIN**, **Business Style**, **Address**, **Contact Person**, **Phone**, **Email**: how to reach and bill them. Each order keeps the name, TIN and address it was taken with, so a change here does not change an order already confirmed. The address is where a delivery goes unless the order says otherwise.
- **VAT**: **Regular** (prices include VAT), **Zero-rated** (an exporter or PEZA-registered buyer: sales without VAT, recorded as zero-rated) or **Exempt** (a VAT-exempt buyer: sales without VAT, recorded as VAT-exempt).
- **Withholding Tax %**: the expanded withholding tax they deduct as a withholding agent, usually **1** for goods, 0 if they deduct none. At most 15.
- **Payment Terms (Days)**: 0 for cash on delivery, 30 for 30 days.
- **Credit Limit**: when set, an order whose amount due is over it is flagged, not refused.
- **Senior Citizen or PWD card**: for an individual who has one, the **Card** (Senior Citizen or PWD) and its **ID Number**. Their orders take the card, with their name, as the customer is selected; select **SC/PWD** on each line that is for their own use.
- **Their prices**: typed straight into the table, as an order's products are. In the empty row at the foot, select the **Product**: its line starts at the list price, and you type their price over it in **Their Price** (with VAT, as the list price is); **Difference** shows how far it is from the list price. Their orders price that product at this instead of the list price. A product has one price a customer: selecting one they have a price for already selects its line. **Remove Price** takes the selected one off.
- **Active**: only active customers are offered on a new order. A customer with orders cannot be deleted: clear **Active** instead.

## 6. Products

The list shows the products in folders by their **Category**.

- **Name**: unique.
- **Category**: the folder it is listed in, such as *Breads* or *Pastries*, selected from the categories (type a few letters of its name). For a new product, the list shows beside each category the code selecting it would give. Typing a name that is not a category yet asks whether to add it, with its **Code Format**: it offers one made from the name (*Cookies* is offered *COO-####*), which you can type over, or clear for none. **Cancel** puts back the category the product had.
- **Code**: unique. A new product takes it from its category's code format (Settings → Product Categories) the moment the category is selected: clicked in the list, chosen with the arrow keys, Enter or Tab, or its whole name typed (*breads* will do), which also closes the list, so the code shows below it at once; part of a name waits for Enter or Tab. Selecting *Breads*, with the format *BRD-####*, gives it the next of *BRD-0001*, *BRD-0002* and on. Selecting another category moves the code to that one's, until you type a code of your own over it, which then stays. A category with no format leaves the code for you to type, such as *PAN-001*. If someone else saves a product with the same code meanwhile, the code moves on to the next once the list is read again (on coming back to Products, or closing Settings). A saved product keeps its code when its category changes: its orders, and TinapayanBMS, know it by it.
- **Unit**: how it is sold, such as *pc*, *box* or *dozen*.
- **List Price**: the price for anyone without a price of their own, **including VAT** when it is VATable.
- **Vatable**: selected for a product sold with VAT. Clear it for one that is not (it is then VAT-exempt sales to anyone).
- **TinapayanRMS Product**: the product's number in TinapayanRMS, for one Production makes. TinapayanBMS makes the order's lines that have one; a product without one (a drink purchased in, say) is noted on the order for Production but not made.
- **Active**: only active products are offered on a new order. A product on an order cannot be deleted: clear **Active** instead.

## 7. Sales Orders

The list shows the orders in a folder for each day they were taken, newest first, each with its number (a draft, which has none yet, shows as **Draft**), customer, total and where it is, on a coloured badge: grey for a draft, blue for confirmed, green for completed and red for cancelled. **Show**, over the list, selects which: **Open** (drafts and confirmed, as it starts), **Drafts**, **Confirmed**, **Completed**, **Cancelled** or **All**.

### Taking an order

1. Press **New** (+). The order is dated today, needed tomorrow.
2. Select the **Customer**. Their VAT, withholding tax, terms, address and card come with them, and any lines already on the order are priced at their prices. Someone who is not a customer yet: type their name and leave the box (**Tab**). TinapayanSMS asks whether to add them, with their **Name** as it is to be kept and their **Kind** (**Business** or **Individual**). **OK** adds them, with the next customer code, regular VAT, no withholding and cash terms, and selects them for the order; fill in their TIN, address and the rest under **Customers** later. **Cancel** adds no one and puts back the customer the order had.
3. Set **Needed On** and, if it matters, **Needed At**; **Pickup or Delivery**, and for a delivery, **Deliver To**; **Their Reference** (their PO number, say).
4. Type the products straight into the **Products** table, as a sub-recipe's ingredients are typed in TinapayanRMS. In the empty row at the foot, select the **Product** (type a few letters of its name): the line takes its code, unit and the customer's price, and a quantity of 1. Then **Tab** to the **Quantity**, and on to the **Unit Price** and **Discount %** if they differ. A new empty row comes under it for the next product. Selecting another product for a line prices it afresh and keeps its quantity.
   - **Insert Line** (or the **Insert** key) puts an empty line in above the one selected; **Remove Line** takes the selected line off. Drag a line by its left edge to move it.
   - A line with no product selected is not saved: the order says so over its fields until you select one or remove the line.
5. **Save** keeps it as a **draft**, which can still be changed or deleted. A draft has no number yet: its tab reads *Draft for* and the customer.
6. **Confirm** saves it as confirmed: it takes its number, *SO-2026-0001*, and it is fixed from then on (only its **Notes** can change). A confirmed order is what TinapayanBMS takes for Production.

### Discounts and taxes

- **Discount %** on a line takes that off the line's price. **Order Discount %** takes that off every line, after the line's own: 10% then 5% is 14.5% in all.
- **Senior Citizen or PWD**: select **SC/PWD** on each line that is for their own use (an empty box shows on the line the pointer is over or you are typing in, as a line's list arrows do; a selected one always shows). The order needs the **Card**, the **Name** on it and its **ID Number** (they come from the customer when the customer has one). Those lines are VAT-exempt, then the SC/PWD discount (20%) is removed from the price without VAT. Such a line takes no other discount: the law gives the higher of the two, not both, and the order warns if one has.
- **VAT Rate %** and **Withholding Tax %** come from Settings and the customer, and can be changed on the order: for a customer who deducts withholding on this order only, say.

### The totals

The card under the lines shows what the order comes to, as an invoice shows it:

| Line | What it is |
|---|---|
| **Gross** | Every line's quantity times its price, with VAT |
| **Less discounts** | The lines' and the order's discounts |
| **Less VAT** | The VAT removed from the lines that do not pay it: a Senior Citizen's or PWD's, and every VATable line of an Exempt or Zero-rated buyer |
| **Less SC/PWD discount** | Their 20% |
| **Total** | What the order sells for |
| **Less withholding tax** | The customer's withholding, on the sale net of VAT |
| **Amount Due** | What they pay |

Beside it, the total split as the BIR asks for it: **VATable sales**, **VAT**, **VAT-exempt sales** and **Zero-rated sales**.

### Warnings

Over the fields, in amber, the order says what is worth a second look without refusing it: a line with no product yet, a customer no longer active, an order whose amount due is over the customer's credit limit, a Senior Citizen's or PWD's line with a discount of its own.

### After it is confirmed

- **Complete** when it has been collected or delivered.
- **Cancel Order** asks the reason, and cancels it. It stays on record with its reason. If TinapayanBMS took it already, it hears of the cancellation at its next sync.
- **Delete** deletes a draft, after asking. A confirmed order cannot be deleted, only cancelled.
- **Copy to New** starts a new draft with this order's customer and products, dated today: for a customer who orders the same again.

### Printing an order

Press the **Print** button over the order (the printer). It opens a preview, with a choice of what to print at its top left:

- **Sales Order**: for the customer. The order's number and dates, the customer, every product with its price, discount and amount, the totals and the VAT split. A draft prints with **DRAFT** across its top, and a cancelled order with **CANCELLED** and the reason.
- **Delivery Slip** (or **Pickup Slip**): goes with the goods, once the order is confirmed. The products and quantities with a check box for each, where they go, and lines for whoever releases them and whoever receives them to sign. **It has no prices on it**, so it can go past people they are not for.

Then **Print** opens the computer's print window, and **Export to PDF** saves the same pages to a file, to e-mail for instance.

Neither is an official receipt or invoice, and each says so at its foot: use the business's own registered forms for those. What prints is the order **as saved**, so the button waits while there are changes you have not saved.

## 8. How an order is calculated

For each line, to the centavo, rounding half away from zero:

1. **Gross** = quantity × price (with VAT).
2. **Discount** = gross × (line's discount, then the order's).
3. For a **Senior Citizen's or PWD's** line instead: no discount; **less VAT** = gross − gross ÷ 1.12, and the **SC/PWD discount** = 20% of the gross without VAT.
4. For a VATable line of an **Exempt** or **Zero-rated** buyer: **less VAT** = (gross − discount) − (gross − discount) ÷ 1.12.
5. **Amount** = gross − discount − less VAT − SC/PWD discount.
6. The amount is split: for a VATable product and a Regular buyer, **VATable** = amount ÷ 1.12 and **VAT** = the rest; for an Exempt buyer, a product that is not VATable or an SC/PWD line, **VAT-exempt** = the amount (without VAT); for a Zero-rated buyer, **zero-rated** = the amount without VAT.

For the order: the totals are the lines' sums; **withholding tax** = the order's rate × the sale net of VAT, the SC/PWD lines aside; **amount due** = total − withholding.

Take 100 pieces of Pandesal at ₱5.00 for a business at 1% withholding: gross ₱500.00; VATable ₱446.43 and VAT ₱53.57; withholding ₱4.46; amount due ₱495.54.

## 9. Reports

Select the dates, **From** and **To** (or **Today**, **Tomorrow**, **This Month**, **Last Month**), and the report, then press **Run**. Only confirmed and completed orders count; drafts and cancelled orders do not. The sales reports go by the day each order was taken; **Production** goes by the day it is needed.

- **By Day**: each day's orders, as the order's totals have them: gross, discounts, less VAT, the SC/PWD discount, the VAT split (VATable sales, VAT, VAT-exempt and zero-rated sales), total, withholding and amount due.
- **By Customer**: each customer's orders, total, withholding and amount due, most first.
- **By Product**: each product's quantity, gross, discounts (the SC/PWD discount among them), less VAT and amount, most first.
- **Senior Citizen & PWD**: each SC/PWD sale with the card's name and ID number, the VAT it did not pay and its discount, as the BIR's sales book for them asks.

**Export to Excel** saves all four for the dates last run, each on a sheet of its own, in a workbook named for them (*Sales 2026-12-01 to 2026-12-07*). Changed the dates since? Press **Run** first.

### Production

What to make: every order confirmed (or already handed over) that is needed on the days selected, added up product by product. Select **Production**, then **Tomorrow** (or the days you want).

- Each day has its own list. Each product shows its **Ordered** total in bold, with the orders behind it listed under it: the order's number, customer, when it is needed (**Any time** if no time was given), pickup or delivery, and how many. An order already handed over says so.
- **Produced**: type how many have been made so far, and leave the box (**Tab**). It is kept at once, for every computer. **Remaining** shows what is left, in orange; **Done** once it is all made, and **+20 extra** when more was made than ordered. As more comes out, type the new total made over it (300, then 500), not just the new batch.
- If someone on another computer typed a product's count after you ran the report, yours is not saved: the report shows theirs, and you can enter yours again if it is still correct.
- Products that are not made in the business (those with no TinapayanRMS product, such as a drink purchased in) are listed after the rest under **Not made in-house**, so nothing ordered is missed, with nothing to count.
- An order cancelled after its products were made drops out of the total, and what was made for it shows as extra.

**Export to Excel**, with Production selected, saves the report on one sheet (*Production 2026-12-09 to 2026-12-09*): each product's row with its totals, and its orders under it, grouped so Excel can fold them away.

## 10. Sending orders to TinapayanBMS

TinapayanBMS takes the confirmed sales orders into its Order Register itself, through TinapayanSMS's **Sales Order API**, a small program on the computer that holds TinapayanSMS's data. Nothing is sent manually.

1. **On the computer that holds the data**, your system administrator sets the Sales Order API up, once, with TinapayanSMS's setup: answer **y** when it asks whether this computer runs the **Sales Order API**, or, where TinapayanSMS is already installed, run setup again and select **Add the Sales Order API** (see [Install TinapayanSMS with its setup](#install-tinapayansms-with-its-setup)). Setup makes the database account it reads with, one that can only read, starts it as a Windows service, *TinapayanSMS Sales Order API*, which starts with the computer, and checks it answers. At the end it offers to show its **key**, for TinapayanBMS. One set up before keeps the key it had.
2. **In TinapayanBMS**, on each computer that should take the orders, open **Settings → Sales Order API**, type the address, `http://` and that computer's name and `:5291`, and the key, then press **Save and Test**.

Each later setup updates the Sales Order API with the application, and keeps its key. Taking it off with setup keeps the key too; `Uninstall-SalesOrderApi.ps1`, in `C:\Program Files\TinapayanSMS\Scripts`, removes both.

From then on, each TinapayanBMS sync (at the start, every 30 minutes, and its **Sync** button) takes the orders confirmed or cancelled since the last one:

- A **confirmed** order comes as a Sales Order from the store **TinapayanSMS**, by its number, for Production to check and accept as usual. Only its lines with a TinapayanRMS product come; the others are named in its notes.
- An order **cancelled** before Production accepted it is marked not accepted, with your reason.
- An order cancelled **after** Production accepted it is left alone, and TinapayanBMS says so for someone to deal with manually.
- Drafts never go; a completed order needs nothing more from Production.

## 11. Vim keys

With **Vim keys** selected in Settings → Keyboard, the keyboard moves round the application: **j**/**k** down and up, **h**/**l** left and right, **gg**/**G** the first and last row, **gt**/**gT** the next and previous screen (with Settings open, its tabs), **H**/**L** Back and Forward, **/** the list's search, **f** labels to click by, **i** to type, **Esc** to stop, **u** undo, **Ctrl+R** redo. **?** shows every key.

Type **:** and a command, then **Enter**:

| Command | What it does |
|---|---|
| **:w** | Saves the tab showing |
| **:new** | Starts a new one on the screen showing |
| **:delete** | Deletes the one open, asking first |
| **:e** and a name | Opens the one with that name from the screen's list |
| **:orders**, **:customers**, **:products**, **:reports** | Shows that screen |
| **:settings** | Opens Settings. While it is open, **:w**, **:new**, **:delete** and **:e** do nothing to the screen under it |
| **:help** | Lists every key and command |

## 12. Troubleshooting

| What you see | What to do |
|---|---|
| "Select the customer the order is for." | Select one in **Customer** before saving. |
| "That customer no longer exists" | Someone deleted the customer on another computer. Select another. |
| A customer or product is not offered on a new order | It is not **Active**. Select it on its screen. |
| "… has an order, so they stay" | Clear **Active** instead, so they are no longer offered. |
| "Another user saved … after you opened it" | See [Lists and tabs](#lists-and-tabs). |
| A confirmed order cannot be changed | It is fixed once confirmed. Cancel it with the reason, then **Copy to New** and confirm the copy. |
| TinapayanBMS says it could not reach TinapayanSMS | Check that the computer holding TinapayanSMS's data is on and the Sales Order API service is running there, then the address and key in TinapayanBMS's Settings → Sales Order API. |
| TinapayanBMS says "TinapayanSMS did not accept this computer" | The key in TinapayanBMS differs from the Sales Order API's, or it has none yet. Run `Setup-SalesOrderApi.ps1` again on the computer holding the data: it shows how to copy the key. |
| `Setup-SalesOrderApi.ps1` says the service is not working | Its log is in `C:\ProgramData\TinapayanSMS\SalesOrderApi\logs`. If it says the password failed, run `New-DatabaseReader.ps1`, then `Setup-SalesOrderApi.ps1` again. |
| "Could not reach the database" | Check that PostgreSQL is running on the computer that holds the data. On another computer, check that both are on the same network, which Windows on the one holding the data has as **Private** (see [Use TinapayanSMS on several computers](#use-tinapayansms-on-several-computers)). |
| The password is forgotten | On the computer that holds the database, run `powershell -ExecutionPolicy Bypass -File "C:\Program Files\TinapayanSMS\Scripts\Reset-Password.ps1"`. The application then asks for a new one. |
