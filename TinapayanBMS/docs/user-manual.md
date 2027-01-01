# TinapayanBMS — User Manual

TinapayanBMS plans what to make, helps you weigh a mix's ingredients ahead of time, and keeps track of the packs. Each batch of a mix is weighed into a few packs, one for each **component group**, such as Main (flour, water, yeast), Dry and Wet. Each pack gets a label. The application remembers when it was weighed, when it should be used by, and whether it was used or discarded.

The recipes come from **TinapayanRMS**, the business's recipe and costing application. TinapayanBMS keeps a copy of them, and brings it up to date from TinapayanRMS when it opens and whenever you press **Sync**. So it keeps working when TinapayanRMS's computer is off. TinapayanBMS never changes a recipe. To change one, change it in TinapayanRMS, then sync.

## Contents

1. [Key ideas](#1-key-ideas)
2. [Getting around the application](#2-getting-around-the-application)
3. [First-time setup](#3-first-time-setup)
4. [Settings](#4-settings)
5. [Sync from TinapayanRMS](#5-sync-from-tinapayanrms)
6. [Orders](#6-orders)
7. [Standing Orders](#7-standing-orders)
8. [Plan](#8-plan)
9. [Prepare](#9-prepare)
10. [Batch Sheets](#10-batch-sheets)
11. [Daily Checks](#11-daily-checks)
12. [Stock](#12-stock)
13. [Packs](#13-packs)
14. [Batches](#14-batches)
15. [Mixes](#15-mixes)
16. [Groups](#16-groups)
17. [Products](#17-products)
18. [Vim keys](#18-vim-keys)
19. [Troubleshooting](#19-troubleshooting)

---

## 1. Key ideas

- **Mix**: a recipe from TinapayanRMS's Sub-Assemblies, such as Pandesal Dough, a filling or a topping, with the grams of each ingredient in one batch.
- **The copy**: TinapayanBMS's own copy of TinapayanRMS's mixes, ingredients and packaging, and its products with each one's recipe, packaging, price and cost. Every screen reads it. A sync replaces it with what TinapayanRMS has now. Every computer running TinapayanBMS shares the one copy.
- **Order**: a customer's Sales Order or a store's replenishment order, forwarded by the Main Store. Production checks it against each product's rule (its notice, how many the business can make in a day, and QA's limits for a high-risk product), then accepts it or says why not, as the order procedure (SOP-PRD-001) has it. The [Orders](#6-orders) screen is the register of them all.
- **Plan**: the products to make and how many of each. TinapayanBMS calculates the mixes and batches they take, what to purchase for them and what they sell for. Planning moved here from TinapayanRMS, whose Production Plan screen is gone.
- **Component group**: a part of a batch weighed into a pack of its own. TinapayanBMS starts with **Main**, **Dry** and **Wet**. You can rename them, add more, or delete them.
- **Dividing a mix**: on the [Mixes](#15-mixes) screen you choose, mix by mix, which ingredient goes into which group. One ingredient can be split between groups, for example 900 g of a batch's 1,200 g of sugar in Main and 300 g in Wet. Until a mix is divided, all its ingredients go in the first group, so it weighs as one pack a batch.
- **Pack**: one group of one batch of one mix, for example *Pandesal Dough, batch 1 of 2, Dry*. Its number is printed on its label.
- **Use-by**: how many hours a group's packs keep after weighing. A Wet pack might keep 12 hours, and a Dry one might have no limit.
- **Stock card**: one raw material's grams in the pre-weigh department, where the kits are weighed from, lot by lot: brought over from the warehouse, used, lost or adjusted, with its balance. The warehouse's own stock is TinapayanMMS's. Nothing on a card is changed once it is posted: a mistake is put right by another line. See [Stock](#12-stock).

## 2. Getting around the application

### The main window

- **The window** opens in the middle of the screen the mouse pointer is on. Only one copy of TinapayanBMS opens on the computer at a time: opening it again brings the window that is open to the front. If it is open in another Windows sign-in on the computer, it says so and does not open.
- **The window does not zoom**: Ctrl with the mouse wheel, Ctrl with **+**, **-** or **0**, and a pinch on a touchpad leave it as it is. To make everything larger, change the scale in Windows' display settings.
- **The title bar**, along the top, has the business's name on the left. On the right are when the copy of TinapayanRMS's recipes was made, **Sync** (see [Sync from TinapayanRMS](#5-sync-from-tinapayanrms)), **Find**, **Lock** (see [Signing in and locking](#signing-in-and-locking)), **Back** and **Forward**, then **Minimize**, **Maximize** and **Close**. Drag the title bar by any empty part of it to move the window, drag it to the top of the screen or double-click it to make the window fill the screen, and right-click it for Windows' own window menu. While the window fills the screen, **Maximize** becomes **Restore Down**.
- **The activity bar**, the strip of icons down the left edge of the window, opens the screens: **Orders**, **Standing Orders**, **Prepare**, **Batch Sheets**, **Daily Checks**, **Stock**, **Plan**, **Packs**, **Mixes**, **Groups** and **Products** from the top, and **Settings** (the gear) at the bottom. Hold the pointer over an icon to see its name. The screen showing has its icon darker, with a coloured line on its left. TinapayanBMS opens on **Prepare**.
- **Back and Forward** (the arrows at the top right, or **Alt+Left** and **Alt+Right**) move between the screens, orders, groups, mixes, products, packs and plans you have shown, Settings' tabs included, like a web browser.
- **Find** (the magnifier at the top right, before Lock, or **Ctrl+K** from anywhere) looks up an order by its number or customer, a group, a mix, a product or a saved plan by name, or a pack by its number (*#41*), and opens it on its screen. Type part of the name: every word you type has to be in the name, in any order, and capitals and accents do not matter. The closest names come first. **Up** and **Down** select one, **Enter** or a double-click opens it, and **Esc** closes Find.
- **Closing the window** closes the application. What you have saved is kept. While **Settings → Database** is backing up, copying or restoring, the window does not close, and a red notice says why: close it once that is done (a restore restarts the application by itself).

### Signing in and locking

The application has one password, for everyone who uses it: there is no user name.

- **When the application opens** it asks for the password before it shows anything else: the whole window, under its title bar, is the sign-in page, with the application's name, the password box and the button in a column down the middle. Type it and press **Enter** or **Sign In**. The very first time, or after the password was cleared (see [Troubleshooting](#19-troubleshooting)), it asks you to **set** one instead: type it in both boxes, at least 6 characters. Capitals, spaces and accents all count, exactly as typed.
- **Lock** (the padlock at the top right, after **Sync**) covers the window with the password box at once, for when you step away. Everything stays as you left it underneath, changes not yet saved included, and the password brings you back to it. While it is locked, only the password box takes typing, and the title bar keeps just **Minimize**, **Maximize** and **Close**.
- **The window locks itself** after 15 minutes without a key press, a click, a scroll or a mouse movement in it. Change the time, or turn it off, in [Settings → Security](#security). A sync or a backup carries on while it is locked; if a sync fails meanwhile, its red notice shows once you sign in.
- **A wrong password** says so, and the box empties. After five wrong ones in a row, the next try has to wait 30 seconds.
- **Closing a locked window** still asks about changes you have not saved, as it always does.
- The password is kept in the application's data, so it is the same for every Windows user and every computer on the database, and a backup keeps the password it had: restoring an older backup brings back the password from then. Anyone who can sign in to Windows as the application's user on the computer that holds the database can clear it (see [Troubleshooting](#19-troubleshooting)), so keep that Windows sign-in to yourself too.

### What an update does

A new version of the application sometimes needs to add to how the data is kept, such as the table for the password. You do not have to do anything for it:

- **The first time the new version opens**, before it asks for the password, it sees the data is from an earlier version. It takes a backup of it, listed in **Settings → Database** as **Before update**, then brings the data up to the new version. The password box says so while it works; it takes a few seconds. This happens once: the next start opens as usual.
- **On a computer where the application's data is not there yet**, the application makes it, empty, and asks you to set a password. Then set things up as in [First-time setup](#3-first-time-setup), or restore a backup in Settings → Database.
- **If several computers use the same data**, update them all. The first one to open the new version updates the data, and a computer still on the older version then will not open, saying the data was updated by a newer version: install the newer version there too.
- **If the backup cannot be taken**, nothing is changed and the password box says why. Nothing is updated without a backup to go back to.

## 3. First-time setup

1. **On the computer that holds the TinapayanRMS database**, turn on recipe sharing: see *Share the recipes with TinapayanBMS* in TinapayanRMS's user manual. It installs TinapayanRMS's **Recipe API**, a small program that runs in the background.
2. **Install TinapayanBMS** with its setup, on the computer that holds the data first ([Install TinapayanBMS with its setup](#install-tinapayanbms-with-its-setup), below). It sets PostgreSQL up too. To bring the data from another computer, copy its newest backup here, and once the application is open and has its password, restore it in **Settings → Database** (**Restore from File…**).
3. **Open TinapayanBMS.** The first time, it makes its data, empty, and asks you to set the application's password (see [Signing in and locking](#signing-in-and-locking)). Then press the gear at the bottom of the strip of icons down the window's left edge, and connect it to TinapayanRMS on the **Recipe API** tab (see [Settings](#4-settings)). **Save and Test** then syncs, so the screens fill with TinapayanRMS's recipes.
4. **Divide the mixes into groups.** Check the groups on the **Groups** screen (see [Groups](#16-groups)), then on the **Mixes** screen move each mix's ingredients into the groups they are weighed into (see [Mixes](#15-mixes)). A mix you have not divided yet weighs as one pack a batch, in the first group.
5. **Set up the orders.** In **Settings → Orders**, add the stores whose orders the Main Store forwards and set the cut-off time (see [Orders](#orders)). In **Settings → Staff**, add the people who sign for the steps, with their roles (see [Staff](#staff)). Then, on the **Products** screen, give each product the rule its orders are checked against: its minimum notice, how many the business can make in a day, and, for the products on QA's High-Risk Product List, QA's limits and the storage instruction for the customer (see [Products](#17-products)).
6. **More than one computer?** All of them share one database: see [Use TinapayanBMS on several computers](#use-tinapayanbms-on-several-computers).

### Install TinapayanBMS with its setup

Your system administrator installs TinapayanBMS with its setup, a file named like `TinapayanBMS-Setup-1.0.80.exe`, the same kind as the business's other applications'. It runs in a terminal window and says each step as it does it. It puts TinapayanBMS in `C:\Program Files\TinapayanBMS` for every Windows user, with shortcuts in the Start menu and on the Desktop, and installs whatever the computer lacks, downloading it: Microsoft Edge WebView2, the .NET 11 Runtime and PostgreSQL 19 with pgAdmin. `…-Offline.exe` carries them all, for a computer with no internet. Windows asks for an administrator as it starts, and may warn, as setup is not signed yet: choose **More info**, then **Run anyway**.

**If anything fails, setup restores everything**: a failure, Ctrl+C, the window closed or the power cut part-way. TinapayanBMS is then as it was before setup started, its data included, and the screen says so.

1. Close TinapayanBMS if it is open, for every Windows user of the computer.
2. Open the setup file. It asks:
   - **where the database is**: on this computer; on this computer, with the business's other computers let in to use it; or on another computer (see [Use TinapayanBMS on several computers](#use-tinapayanbms-on-several-computers));
   - the **database's name**: press Enter to take **tinapayan**, the one database the business's applications share, each in a part of its own that the others cannot open;
   - the password of PostgreSQL's *postgres* account, only where someone else installed PostgreSQL on this computer and no setup has kept it yet. It is kept for the computer's administrators alone.
3. Setup lists what it will do. Answer **y** to go ahead. At the end it offers to open the application.

**To update**, run the newer setup the same way. It keeps the database as it was, backs the data up first (**Before update** in **Settings → Backups**), and will not install over a newer version. It also updates a TinapayanBMS the older installer (`TinapayanBMS-1.0.<n>-x64.msi`) installed. The first time, it moves the data from the database TinapayanBMS had to itself (*tinapayanbms*) into *tinapayan*: it counts every table's rows before and after, and restores everything if they differ. The old database stays on the computer, kept only to be read.

**Setup run again**, or **Modify** for **TinapayanBMS** in **Settings > Apps > Installed apps**, offers to let the business's other computers use the database or keep them out, to repair TinapayanBMS, or to uninstall it. Uninstalling keeps PostgreSQL, the data and its backups, so installing again carries on where it left off.

**To install or update several of the business's applications at once**, your system administrator can run `TinapayanSystems-Setup-1.0.<n>.exe` instead: one file with all four. It shows which of them the computer has, with those to update chosen already (all of them on a computer with none). Move with **Up** and **Down**, choose or leave out with **Space**, and go on with **Enter**. It asks once where the business's data is, then runs each application's own setup in turn, which asks only what is left, such as whether the computer runs an application's API. An application that fails is restored to its previous state and those done before it stay: run the file again for the rest. Each application is still changed or uninstalled by itself, in **Settings > Apps > Installed apps**.

**For IT**, setup asks nothing with `--yes`: `TinapayanBMS-Setup-1.0.80.exe --yes` installs or updates, and `--help` lists the rest (`--database`, `--postgres-password`, `--other-pcs`, `--server`, `--database-password`, `--repair`, `--uninstall`, `--layout`). It ends with 0 when it is done, 3010 when Windows requires a restart too, 1602 when it was stopped, and 1603 when it failed and restored everything. Its logs are in `C:\ProgramData\TinapayanBMS\Setup\Logs`.

**To remove TinapayanBMS and its data**, after a trial, say, run this in PowerShell as an administrator: `powershell -ExecutionPolicy Bypass -File "C:\Program Files\TinapayanBMS\Scripts\Remove-TinapayanBMS.ps1" -Database tinapayan`. It lists what it will delete and asks you to type the database's name. Only TinapayanBMS's part of the shared database goes: the other applications' data stays.

### Use TinapayanBMS on several computers

One computer holds the database: leave it on while the others use TinapayanBMS. They have to be on the same network, which Windows on that computer has as **Private** (**Settings > Network & internet**). What passes between them is encrypted.

1. **On the computer that holds the database**, choose to allow the business's other computers to use it as you install TinapayanBMS. If it is installed already, run setup again and choose **Allow the business's other computers to use its database**. At the end, setup says the computer's name and offers to show the application's **password for the database**.
2. **On each other computer**, run the same setup and answer that the database is on another computer. Type that computer's name, press Enter for the database's name, and paste the password. Setup tries them before it changes anything.
3. Open TinapayanBMS and sign in with the application's own password: it is the same on every computer.

**To update them**, close TinapayanBMS on every computer, update the computer that holds the database first, then each of the others. Another Windows user of such a computer is asked for the password for the database the first time they open TinapayanBMS.

### Go back from an update that failed

Close TinapayanBMS on every computer. On the computer that holds the database, in PowerShell **as an administrator**, run `powershell -ExecutionPolicy Bypass -File "C:\Program Files\TinapayanBMS\Scripts\Undo-Update.ps1" -Setup <the older setup>` (or `-Msi <the older installer>`). It restores the data as it was just before the update, keeps the updated data aside under a name it shows, and installs the older version. On each other computer, uninstall TinapayanBMS and run the older setup before anyone opens it there.

## 4. Settings

The gear at the bottom of the activity bar, down the window's left edge, opens **Settings**, its pages listed down the left: **Recipe API**, **Sales Order API**, **MMS Server**, **Keyboard**, **Orders**, **Staff**, **Printing**, **Security**, **Database** and **About**. The Recipe API, the Sales Order API, MMS Server and Keyboard are kept for each Windows user on each computer; Orders, Staff, Printing and Security are kept in the application's data, the same for everyone.

### Recipe API

- **Address**: where TinapayanRMS's Recipe API is.
  - On the computer that holds the TinapayanRMS database, it is `http://localhost:5290`.
  - On another computer, put that computer's name or network address in place of `localhost`, for example `http://office-pc:5290` or `http://192.168.1.20:5290`.
  - Left empty, it is `http://localhost:5290`.
- **Key**: leave it empty, unless the Recipe API was given a key. If it was, type the same key here.

Press **Save and Test**. The settings are saved, and TinapayanBMS asks TinapayanRMS whether it answers:

- *"Saved. TinapayanRMS answered at …"*: the connection works.
- *"Saved. Could not reach TinapayanRMS at …"*: the settings are saved, but nothing answered. See [Troubleshooting](#19-troubleshooting).

Then TinapayanBMS syncs from the address it now has. If that fails too, it says so in a red notice at the bottom right.

### Sales Order API

Where TinapayanSMS, the business's sales order application, is, for taking its confirmed sales orders into the Order Register (see [Sales orders from TinapayanSMS](#sales-orders-from-tinapayansms)). Leave the address empty if the business does not use it: then nothing is taken.

- **Address**: `http://localhost:5291` on the computer that holds TinapayanSMS's data; on another computer, that computer's name or address, such as `http://sales-pc:5291`.
- **Key**: the key TinapayanSMS's `Setup-SalesOrderApi.ps1` showed on that computer (run it there again to copy it). Without one, TinapayanSMS answers only its own computer.

Press **Save and Test**. TinapayanBMS asks TinapayanSMS whether it answers (*"Saved. TinapayanSMS answered at …"*), then takes its orders at once. If another application answers at that address, such as TinapayanRMS's Recipe API on port 5290, it says so (*"What answered at … is TinapayanRMS, not TinapayanSMS's Sales Order API"*): TinapayanSMS's is on port 5291. Like the Recipe API, it is kept for each Windows user on each computer.

### MMS Server

Where TinapayanMMS, the application that runs the warehouse, is. The [Stock](#12-stock) screen reads from it what the warehouse has, and sends it production's requisitions. Without it, requirements can still be calculated and pre-weigh counted, but nothing can be asked of the warehouse.

Do this once, in this order:

1. **In TinapayanMMS**, an administrator makes a key for TinapayanBMS in Settings → **Connected Applications**. Its manual has the steps. The key shows only once.
2. **Here**, type the **Address**, `https://`, the name of the computer MMS Server runs on, and `:5292`, such as `https://office-pc:5292`. Paste the **Key**, and press **Save and Test**.
3. The first time, it shows the server's **fingerprint**. Compare it with the one in TinapayanMMS's Settings → **Server Certificate**, and press **Accept Certificate** only if they are. If they are not, another computer is answering: do not accept it.
4. It then says which department the requisitions are for. If that is not production's, make the key again in TinapayanMMS for the right one.

Each raw material needs its item in TinapayanMMS, brought in there with **Import from TinapayanRMS** on its Items screen. TinapayanMMS counts them in kilograms and TinapayanBMS in grams: the two convert between them by themselves. Like the Recipe API, the address and key are kept for each Windows user on each computer.

### Keyboard

Select **Vim keys** to move round the application and run its commands from the keyboard (see [Vim keys](#18-vim-keys)). They are on as soon as you select the box, and off as soon as you clear it. The choice is kept for you on this computer, so each person can have it their own way.

### Orders

What the order procedure works with, kept in the application's data for every computer. It has two cards:

- **Stores**: the stores whose Sales Orders and replenishment orders reach Production through the **Main Store**, which is there to start with. Type a name under **New Store** and press **Add**. Change a store's name, or clear **Active** so it is no longer offered for new orders, then press its **Save**. **Delete** removes a store after asking; it is refused while the store has orders in the register, which keep it: clear Active instead.
- **Cut-Off**: an order received after this time on the day before it is needed goes into the next production cycle, unless the Production Supervisor agrees. Its checks say so. Select the time and press **Save**; clear it for no cut-off.

### Staff

The people who sign for the order procedure's steps, and their roles (SOP-PRD-001, section 2): Production Planner, Dry and Wet Storekeepers, the Purchasing and Warehouse Officer (P&W Officer), Production Supervisor, QA, Line Lead and Upper Management. Wherever a step is signed, the screens offer only those who hold its role: who decided for QA on an order, who prepared and who approved a schedule. Whoever prepared a schedule is not offered to approve it.

- **Add** someone: type their name under **New**, select their first role in **As**, and press **Add**. Select their other roles on their row, then press its **Save** (or **Ctrl+S** with the cursor in the row).
- The **P&W Officer** signs nothing in TinapayanBMS any more: purchasing, receiving and releasing are done in TinapayanMMS, where each person signs in.
- An appointed **alternate** is given the role they cover too.
- Someone who leaves is made inactive (clear **Active**, then **Save**), or deleted. What they signed keeps their name either way.

### Printing

How the weighing sheet, the labels and the plan are laid out, printed or exported to PDF. It has two cards, and either card's **Save** (or **Ctrl+S**) keeps both.

**Paper**:

- **Paper**: **A4 (210 × 297 mm)**, **Letter, short (8.5 × 11 in)**, **Long (8.5 × 13 in)** (long bond) or **Legal (8.5 × 14 in)**.
- **Orientation**: **Portrait**, or **Landscape** for the paper on its side.
- **Margins**: **Normal (14 mm)**, **Narrow (8 mm)** or **Wide (20 mm)**. The foot's margin is a little deeper, as the page number is printed in it.

Under them, a line says how much of the paper each page prints on, such as *Printable area: 182 × 267 mm*. The labels fill exactly that, 3 across and 7 down, so select the paper and margins your label sheets are made for, and they line up with the sheet's labels. Choose the same paper in the print window when you print.

**On Each Printout**:

- **Business Name** and **Address Line**: a heading at the top of each printout. Leave both empty for no heading.
- **Logo**: press **Choose…** to select a PNG or JPEG picture of at most 512 KB, printed at the heading's left. **Remove** takes it away. Either takes effect when you press **Save**.
- **Footer Note**: a short line, such as *For internal use only*, printed at the bottom left of every page, opposite the page number. It shows only on paper and in the PDF, not in the preview.
- **Type Size**: **Compact**, **Normal** or **Large**.

These settings are kept in the database, so every computer the business prints from uses them. Before they are saved, printouts are A4, portrait, with normal margins and normal type, and no heading or note.

### Security

The application's password and how soon the window locks itself (see [Signing in and locking](#signing-in-and-locking)). Both are kept in the application's data, not just for you.

- **Password**: to change it, type the **Current Password**, then the new one in **New Password** and again in **Confirm Password**, and press **Change Password** (or **Enter**). The boxes empty after each try. If there is no password (after restoring a backup from before passwords, say), there is no Current Password box: type the new one twice and press **Set Password**.
- **Auto-Lock**: **Lock After (Minutes)** is how long the window waits, with no key press, click, scroll or mouse movement in it, before it locks itself: 1 to 240, or **0** to lock it only when you click **Lock**. Press **Save**; it takes effect at once.

### Database

Backups of all of the application's data: the groups, the mixes' division, every pack, the saved plans, the copy of TinapayanRMS's recipes, and the password.

- **Folder** shows where the backups are kept, *C:\ProgramData\TinapayanBMS\Backups*. **Open Folder** shows it in File Explorer. Only the Windows user who uses TinapayanBMS on this computer (and its administrators) can open the folder: a backup holds all the data. If the application says the folder belongs to another Windows user, ask your system administrator to make you the folder's owner, or to delete it after copying out any backups worth keeping, so the application makes it again for you. After an update, open the application first as the Windows user who uses it: bringing the data up to the new version needs a backup, which no other Windows user can take.
- The list shows every backup, newest first: when it was **Taken**, its **Kind** and its **Size (MB)**.
  - **Manual**: taken with **Back Up Now**.
  - **Automatic**: the application takes one by itself each day, while it is open: when it starts, and if it is left open overnight, within the hour after midnight. The newest 14 are kept, and older automatic ones are deleted.
  - **Before restore**: the safety backup a restore takes of the data it replaces.
  - **Before update**: the safety backup the application takes the first time a new version opens, before it brings the data up to that version (see [What an update does](#what-an-update-does)).
  - **Copied in**: a backup brought in with **Restore from File…**.
  - Only automatic backups are ever deleted by the application. Delete others in File Explorer when you no longer need them.
- **Also Copy To** is a second folder each automatic backup is copied to as well, such as a USB stick that stays plugged in or a OneDrive folder. Press **Choose…** to select it: the newest automatic backup is copied there immediately. The newest 14 automatic backups are kept there too; nothing else in the folder is touched. **Stop Copying** stops it, and leaves what was copied. If the folder is not there when a backup is taken (the USB stick was removed), the backup is still taken here, and a note in amber says it was not copied. The note stays until a copy goes through or you change the folder. The folder is kept for you on this computer.
  - While **Also Copy To** is empty, a reminder across the top of every screen says every backup is on this computer only. **Choose a Folder** opens this page, and **×** hides the reminder until TinapayanBMS starts again.
- **Last Proved** says when a backup was last checked by restoring it. Once a week, after the day's automatic backup, the application restores the newest backup it took itself into a scratch copy (never a file put in the folder manually, or changed since the application wrote it), counts the groups, packs, saved plans and copied mixes in it, and deletes the copy. Your data is not touched, and nothing changes on the screens. This shows that the backups would bring the data back. If the backup will not restore, a note in amber under **Last Proved** says why. A warning across the top of every screen says so too, until a backup restores. The application tries again the next day. Contact your system administrator.
- If an automatic backup cannot be taken, a note in amber under **Folder** says why, and the application tries again within the hour. The note stays until one is taken, even if you close the application and open it again. If they keep failing, and the newest backup is three days old or more, a warning across the top of every screen says so until a backup is taken. Contact your system administrator.
- A file in the folder ending in *.partial* is a backup still being written, or one that was cut short, by a power cut for example. It is not listed, it cannot be restored, and the application deletes one that is left behind after a day.
- **Back Up Now** takes a backup immediately.
- **Copy To…** saves a copy of the backup selected in the list where you choose, such as a USB stick. Do this now and then: backups kept only on this computer are lost with it if it breaks.
- **Restore** puts the backup selected in the list back, in place of all of the application's data. It asks first, saying when the backup was taken. Then it takes a safety backup of the data as it is, restores the backup, and every screen starts afresh with the restored data. Anything saved since the backup was taken is lost, and so is anything not yet saved on another screen. With several computers on the data, the others see the restored data the next time they read it.
  - A backup from an earlier version of TinapayanBMS is brought up to date as it is restored.
  - A backup from a later version is refused, and nothing changes. Update the application first.
  - A backup is checked and brought up to date before it takes the data's place. If it is refused, or anything fails part-way, the data stays as it was.
- **Restore from File…** restores a backup file from elsewhere, such as a USB stick or another computer. Select the file, and it is copied into the folder and restored as above.

A backup or a restore can take a little while. The tab says what it is doing until it is done, and the window cannot be closed meanwhile. If the computer goes off in the middle of a restore, the application restores the data as it was before the restore the next time it starts.

### About

Which version this is, what it runs on, and what it is connected to: the first things to look at when the application works on one computer and not on another.

- **TinapayanBMS**: its **Version** (*1.0.800 (commit 6c89b34)*, say), this **Computer**'s name, the versions of **Windows**, **.NET** and **WebView2** it runs on, and the **Folder** it is installed in and the one its **Logs** are in.
- **Database**: its **Name**, the application's **Section** of it, the **Server** (the computer PostgreSQL is on, and its port), where the **Backups** are, and the **PostgreSQL** version.
- **Connected To**: where this computer reaches TinapayanRMS's **Recipe API**, TinapayanSMS's **Sales Order API** and **MMS Server**, or *Not connected*.

If the database cannot be reached, its card says so in amber, and the rest still shows. **Copy** puts all of it on the clipboard, to paste into a message when you ask for help: there is no password or key in it.

## 5. Sync from TinapayanRMS

The top right of the window says when the copy was last brought up to date, for example *Synced today, 7:42 AM · 84 mixes*. Before the first sync it says *Never synced from TinapayanRMS*.

- **When TinapayanBMS opens**, it syncs by itself, and again every half hour while it is open. The screens show the copy at once, then show what the sync brought once it is done.
- **The Sync button** (the two circling arrows at the top right, after the time of the last sync) syncs again: press it after changing a recipe in TinapayanRMS. While it syncs, the top right says *Syncing from TinapayanRMS…* and the button cannot be pressed. Then it says what it copied, for example *"Synced from TinapayanRMS: 84 mixes, 120 ingredients and 69 products."*, and the screen showing reads the copy again.
- **A sync copies** every mix and its ingredients; every ingredient with its category (what a made ingredient is made from, and what a linked one is cut from); every ingredient and packaging material with its cost and what it is purchased in, at its brand's price; and every product with its recipe, its packaging, its price and cost, and the Wastage % it is priced with.
- **If TinapayanRMS cannot be reached**, the sync says why in a red notice at the bottom right, and the screens keep the copy they had. When it is the sync as TinapayanBMS opens, the notice shows once the window is open. Everything still works: only the copy is as old as the time at the top right says.

A mix or product removed from TinapayanRMS is gone from the copy after the next sync. Packs already weighed from it keep what they were weighed with.

## 6. Orders

The **Orders** screen is the **Order Register** of the order procedure (SOP-PRD-001, *Consolidated Order to Batching*). Every order reaches Production through the **Main Store**: a customer's **Sales Order**, taken by a store, or a store's **replenishment** order for its own shelves. Production checks each one, then accepts it or says why it cannot. The store confirms to the customer only once the acceptance is back. Price, payment and the customer relationship stay with the stores, so there are no prices here.

The list on the left shows the orders in a folder for each day they are needed, soonest first, with each one's store, customer and status, on a coloured badge: grey for received, amber while an answer is awaited, blue for accepted, green for released, and red for not accepted or replaced. **Show** selects which: **Current** (being checked, and accepted but not yet released) to start with, **Being checked**, **Accepted**, **Closed** (not accepted, replaced or released) or **All**. The search finds an order by its number, its store or its customer. Orders open in tabs, as groups do (see [Groups](#16-groups)), and **Find** finds them by number or customer.

### The procedure, step by step

How the order procedure's steps (SOP-PRD-001, section 4) are done in TinapayanBMS:

| Step | Who | In TinapayanBMS |
|---|---|---|
| 1. Log each order | Production Planner | **Orders**: **+**, or **Generate** on [Standing Orders](#7-standing-orders) |
| 2–3. Check it, and its high-risk products against QA's limits (C1, C2) | Production Planner; QA | The order's **Checks**, and **QA's Decision** where one's asked for |
| 4. Offer an alternative, or accept and confirm | Production Planner | **Offer Alternative**, **Customer Agrees**, **Not Accepted**, **Accept**, then **Print** the acceptance |
| 5. Combine the orders into whole batches (C3) | Production Planner | [Plan](#8-plan) → **Orders** → **Load Orders** |
| 5–6. Calculate the raw materials, count pre-weigh, read the warehouse (C4, C5) | Production Planner; Storekeepers | [Stock](#12-stock) → **Requirements**; a count unlike its card on **Adjustments** |
| 7. Purchase the shortfall, approved before it is ordered (C6) | P&W Officer; Upper Management | In **TinapayanMMS** → Purchase Orders |
| 8. Receive and inspect deliveries (C7) | P&W Officer | In **TinapayanMMS** → Receiving, what is delivered for pre-weigh too |
| 9. Draft the schedule | Production Planner | The plan's lines, **Shift** and **Line or Oven**, **Prepared By**, **Save** |
| 10. Approve the schedule (C8) | Production Supervisor | **Approve**; **Revise** to change it |
| 11. Issue the Batch Sheets | Production Planner | **Issue Batch Sheets**, **Print Schedule** |
| 11–13. Send the requisition; approve and release it; count in at pre-weigh (C9, C10) | Production Planner; the warehouse; Storekeepers | [Stock](#12-stock) → **Requisitions**; approved and released in **TinapayanMMS** → Requisitions; counted in here |
| 14. Weigh the kits, and post what they used | Dry and Wet Storekeepers | [Prepare](#9-prepare) → *A schedule's Batch Sheets* → **Print Batch Sheets**, **Record Packs**; then [Batch Sheets](#10-batch-sheets) → **Record Kit**; [Stock](#12-stock) → **Usage** |
| 15–17. Check-weigh, release, receive on the line (C11, C12) | QA; Production Supervisor; Line Lead | [Batch Sheets](#10-batch-sheets) → **Passed**, **Release to Line**, **Received**; the orders are released by themselves |

Purchasing, receiving and the warehouse are TinapayanMMS's. Everything else is in TinapayanBMS: pre-weigh's stock cards, the Material Requirement, Stock Adjustment Requests, the requisitions, and posting what the kits used are the [Stock](#12-stock) screen. The Daily Check Log of scales and chillers is the [Daily Checks](#11-daily-checks) screen.

### Log an order

Press **+** (New Order). A new order is received now, from the Main Store, for tomorrow. Fill in:

- **Kind**: Sales Order or Replenishment.
- **Store** and **Order Number**: the store it came from (Settings → [Orders](#orders) keeps the list) and the number the store gave it. Two orders from one store cannot share a number.
- **Customer**: a Sales Order's customer.
- **Received**: when it reached the Production Planner, which the notice and the cut-off are counted from.
- **Needed On** and **Needed At**: the pickup or delivery date, and the time if one's asked for.
- **Pickup or Delivery**, and any **Notes**.
- **Products**: select a product, type how many (pieces, the unit of the recipe's yield) and press **Add**. A product added twice adds up. Change a quantity in its cell; **Remove** takes the selected line off. Only the products on the current product list are offered: TinapayanRMS's production-stage products.

**Save** keeps it as received. **Undo** and **Redo** work as everywhere else.

### Sales orders from TinapayanSMS

When the business takes its sales orders in **TinapayanSMS** and its address is set in [Settings → Sales Order API](#sales-order-api), each sync (as the application opens, every half hour, and **Sync**) takes the orders confirmed or cancelled there since the last one:

- **A confirmed order** comes as a **Sales Order** from the store **TinapayanSMS** (added the first time one comes), with its SO number, customer, needed date and time, pickup or delivery, and its products. It is **being checked**, as an order logged manually is: check it, then accept it or say why not. Only the products Production makes come, those with a TinapayanRMS product; the others are named in its notes (*Not made in-house: Coffee.*), with the customer's reference.
- **While it is still being checked**, a change in TinapayanSMS changes it here too.
- **An order cancelled in TinapayanSMS** while it is still being checked is marked **not accepted**, with *Cancelled in TinapayanSMS:* and the reason.
- **Once Production has answered it**, nothing TinapayanSMS does changes it. If it is changed or cancelled there after that, the sync says so in a red notice (*Sales orders from TinapayanSMS need review: …*), naming the order: put it right manually. Each change is said once, not at every sync.
- **An order the Order Register cannot take** (one with no customer's name, for example) is named in the same red notice, once. The other orders still come, and each sync tries that one again, quietly, until it comes or is cancelled in TinapayanSMS.
- The sync says how many came, for example *"From TinapayanSMS: 2 new sales orders, 0 updated and 0 cancelled."* If TinapayanSMS cannot be reached, it says so on its own, and the recipes still sync.

### The checks

Under the order, **Checks** says how it stands as you type, against each product's rule on the [Products](#17-products) screen and the day's other accepted orders:

- **Fails**: it cannot be accepted as ordered. A product is not on the list, it gives less than the product's minimum notice (the check says the earliest it can be ready), or the day would go over what the business can make (the check says how many can still be accepted).
- **QA**: a product on QA's High-Risk Product List would take the day over QA's daily maximum. **QA's Decision** shows: select QA's **Decision** (Accept, Accept with conditions, or Decline), select who in QA **Decided** (QA's staff, from Settings → [Staff](#staff)), and for Accept with conditions write the **Conditions**, such as a later production time, a split delivery or chilled transport.
- **Check**: something for you to look at that does not stop it: a high-risk product's other limits (hours to the customer, holding temperature, chiller space, transport), or an order received after the [cut-off](#orders) the day before.
- **OK**: every check passed.

### Accept, offer an alternative, or close it

- **Accept** saves the order as accepted. It is refused while a check fails or waits for QA, and checked again as it is saved, so two computers cannot between them accept more than a day allows. Then **Print** the acceptance for the Main Store: what is accepted, when, and for a high-risk product QA's storage and consume-by instruction for the customer.
- **Offer Alternative** asks what can be made instead, such as a later date, a smaller quantity, a split delivery or another product, and the order waits for the customer's answer. When the Main Store relays it:
  - **Customer Agrees**: the order is back to being checked. Change it to what was agreed, then Accept.
  - The customer does not want it: **Not Accepted**.
- **Not Accepted** asks the reason and closes the order. It stays in the register with its reason, so declined demand can be reviewed. **Print** the notice for the Main Store. If the customer returns with another request, log it as a new order.
- **Delete** removes an order logged by mistake, after asking. Only an order still being checked can be deleted.

An accepted order's store, dates and products cannot change. A change after acceptance is a new order, as the procedure has it: **Change** opens one holding the accepted order's products, numbered as a change (*SO-12-C1*). Edit it, Save, and it goes through the checks like any order; once it is accepted, the order it changes is marked **Replaced**.

When every Batch Sheet of its schedule has been received on the line ([Batch Sheets](#10-batch-sheets)), the order is released by itself. **Release** marks one done manually, for an order not weighed from Batch Sheets.

## 7. Standing Orders

A **standing order** is a store's regular replenishment, the same products on the same days each week: Branch 2's bread every Monday and Thursday, say. The **Standing Orders** screen keeps them, and makes the [Orders](#6-orders) screen's orders from them, so they need not be typed in each time. Each order it makes is received like any other, and goes through the checks before it is accepted.

The list shows the standing orders by name, with their days, or *Inactive*. They open in tabs, as groups do. In a standing order's tab:

- **Name** and **Store**.
- **First Day** and **Last Day**: the days it runs between. Leave Last Day empty while it goes on.
- **Needed At** and **Pickup or Delivery**, as on an order, and **Notes**, which each order it makes carries.
- **Active**: clear it to stop it making orders without deleting it.
- **Days**: select the days of the week it is for.
- **Products**: as on an order: select a product, type how many, **Add**.

**Save** keeps it; **Delete** removes it, after asking. The orders it made stay in the register.

**Generate**, at the top of the list, makes the orders: select the first and last day it covers (tomorrow to a week on, to start with), and press **Generate**. It makes a received order for each of those days that each active standing order is for, numbered by the standing order's name and the day (*Branch 2 bread 2026-12-03*), and says how many. A day it has made an order for already is skipped, so pressing it twice makes nothing new. It covers at most 92 days at a time.

## 8. Plan

The **Plan** screen is the business's production plan. It was TinapayanRMS's Production Plan screen, which moved here whole: the same batches, shared doughs, half batches and spare, the purchase requisition, what the plan sells for and earns, and what was made and in excess. Its prices and costs are TinapayanRMS's, as of the last sync.

The saved plans are listed on the left, the newest saved first, each with its day. Beside them, each plan you open has a **tab** of its own, as on the [Groups](#16-groups) screen: click a plan to open it in the preview tab (its name in *italics*), double-click it to keep its tab. **+** (New Plan) opens a new plan in a tab of its own; you can have several new plans open at once. A tab with changes you have not saved has a dot after its name, and closing it, or the window, asks whether to save them. Each saved plan has an address of its own, so **Back** and **Forward** step through the plans you have opened.

The first time the screen opens, it opens the saved plan made for today by itself, or else a new plan. On a computer that ran the old version of TinapayanBMS, the plan it was left with opens instead, in a tab of its own, its changes still to save.

At the top of a plan's tab are its buttons, its **Name**, **Make On** and **Half batches**, and a line with what it comes to (*1 mix to make · Sales 1,000.00 · Profit 378.06 · Profit margin 42.3%*). Under them, four buttons select what shows: **Plan**, **Mixing Sheet**, **Purchase Requisition** and **Production Results**.

### The plan

- **Product** and **Units**: select a product (type part of its name to find it), type how many to make (pieces, or boxes for a product sold by the box), and press **Add**. Add every product the day needs. The same product can be on two lines; their units are added together.
- **Pieces**: the pieces the units come to, for a product sold by the box.
- **Sales** and **Profit**: what the units sell for, with VAT, at the product's Current Price in TinapayanRMS, and what they earn over its base cost once the VAT is out. A product with no Current Price is counted at the selling price its costing calculates, and a note under the heading says so.
- Click a line's **Units** to type a new number. **Remove** takes the line you clicked out.
- **Make On**: the day the plan is for, saved with it. Its **✕** takes it away, for a plan for any day.
- **Half batches**: rounds each mix up to the next half batch rather than a whole one, for a kitchen that can mix half a batch.
- **Made** and **Excess**: once the plan is baked, type how many units were made, and how many were in excess unsold, then **Save** the plan. Excess cannot be more than Made. Production Results adds them up.
- **Use spare** buttons, under the table, add a product's spare pieces to the plan: *30 Ube Roll* adds 30 Ube Rolls that the batches already being made have room for, so nothing more is mixed.

**Save** (**Ctrl+S**) keeps the changes, **Undo** (**Ctrl+Z**) takes back the last one, and **Redo** (**Ctrl+Y**) restores it. While a dialog is open over the screen, the keys leave it as it is.

### The mixing sheet

**Mixing Sheet** shows the plan's mixes, calculated again as soon as anything changes:

- **Mix**: what to mix. A dough that several products use is mixed once, in batches enough for them all. A product that adds something of its own to a dough, such as a flavour, makes a mix of its own: *Sweet Dough + Ube Flavour*.
- Beside it, the products it is for and the pieces each takes; at the right, the batches to mix, what they weigh, and the **spare**: the pieces the batches make beyond the plan.
- **Made ingredients**, such as a custard or a syrup the mixes take, come last, with the grams to prepare.

Click a mix to see what goes into it: each ingredient's grams in a batch and in all, or for a made ingredient, what it is made from.

Notes in yellow, under the plan's heading, specify what could not be planned: a product whose recipe has no weight per piece or yield yet, for example. Fix it in TinapayanRMS, then sync.

### Purchase requisition

**Purchase Requisition** lists what to purchase for the plan: every purchased ingredient, made ingredients opened into what they are made of, then the packaging.

- **Needed** and **Unit**: how much, in grams for an ingredient, or pieces or metres for packaging.
- **Purchase** and **Purchase Unit**: whole purchase units to purchase, such as *2 sack*. A material with no price in TinapayanRMS has none.
- **Cost**: what the amount needed costs, at its buffered cost.
- **Purchase Cost**: what the whole units to purchase cost, at their brand's price: the money to take to the market.

The line over the table adds up Cost and Purchase cost.

### Production Results

**Production Results** adds up every saved plan with **Made** typed in, by product category, in pieces: how many were planned and made, how far short they fell, and how many were in excess. *Short by more than its Wastage %* marks a category that fell short by more than the Wastage % its products are priced with in TinapayanRMS: the wastage may be set too low. **Export to Excel** saves the table.

### Print and export

- **Print** opens the Print Preview on the plan: what to make with its sales and profit, the mixing sheet with what goes into each mix, the purchase requisition with its costs, and the notes, on the paper in [Settings → Printing](#printing). **Print** there opens Windows' print window; **Export to PDF** saves the pages as a PDF file.
- **Export to Excel** saves the plan, the mixing sheet with each mix's ingredients folded under it, and the purchase requisition, as the tables show them, to a workbook, each on a sheet of its own.

### Saved plans

- **Save** keeps the plan under the **Name** typed, such as *Saturday*. A saved plan's tab saves over it.
- **Save as New** keeps it as a new plan under the name typed; the tab then shows the new plan, and the one it opened stays as it was saved.
- **Delete** removes the saved plan, after asking, and closes its tab. Its **Del** key and right-click menu in the list do the same.

If another computer saved the same plan after you opened it, your Save is refused, and your changes stay on the screen: note them, close the tab without saving, open the plan again, and make them again.

### From orders: the Production Schedule

A plan made from the accepted orders on the [Orders](#6-orders) screen is the order procedure's **Production Schedule** (SOP-PRD-001, steps 5, 9 and 10). The plan's **Orders** part makes one:

- **Load Orders** takes the accepted orders for the day selected beside it (tomorrow, to start with) that are not on another plan, and combines them: each product's total across the orders becomes a line of the plan, and the plan is for that day, in whole batches (Half batches cannot be selected on a schedule). Taking them again brings in orders accepted since. The orders it covers are listed under it, and an order is on one plan at most, so nothing is made twice.
- On the **Plan** part, a schedule's lines have **Shift** and **Line or Oven** to fill in; the order of the lines is the order they are made in.
- **Prepared By**: select the Production Planner who drafted it, from Settings → [Staff](#staff). **Save** gives the schedule its number, *PS-2026-0001*, the year's next.
- **Approved By** and **Approve**: select the Production Supervisor who approves it, then press Approve. They approve it after checking it against the people, ovens, materials, chiller space, the allergens and the high-risk products' timing. Whoever prepared it is not offered, and only an active Production Supervisor can approve; the plan is saved first. Once it is approved, what it makes cannot change: its day, its orders, and its lines' products, units, shifts and lines. What was made and in excess can still be typed in, and the plan renamed.
- **Revise** unlocks an approved schedule as its next revision (*Revision 1*), to change and have approved again. An approved schedule cannot be deleted until it is revised. If a store changes an order on an approved schedule, the change cannot be accepted until the schedule is revised.
- **Print Schedule** prints the schedule, or exports it to PDF. It lists the orders covered; each product with the orders it serves, how many, the earliest time they are needed, its shift, line or oven and recipe version in TinapayanRMS (*v5, 26 Oct 2026*); the mixes in whole batches with the extra output rounding up makes, to tell the Main Store about, and each mix's allergens, the mixes without one first; when the recipes were synced; and who prepared and approved it, with lines to sign. A draft says it is not approved.
- **Issue Batch Sheets**, once the schedule is approved, issues a Batch Sheet for each whole batch of each mix on it, then one for each made ingredient the mixes take (an icing, a filling), numbered in sequence (*BS-2026-0001*). The mixes without an allergen come first, so a plain batch is made before one with an allergen, and each sheet keeps the allergens in its batch and its products' recipe versions as they were when it was issued. They are issued once for each revision: **Revise** voids them (they keep their numbers), and the revision approved again issues its own. They are weighed and printed on [Prepare](#9-prepare), from the schedule's Batch Sheets. A schedule with sheets issued stays in the records: it cannot be deleted.

### Weigh this plan

**Weigh this Plan** puts the mixing sheet on the **Prepare** screen's worksheet and shows it, ready to record. The worksheet is named for the saved plan, or for its products, and the packs are recorded as being for the plan's **Make On** day.

## 9. Prepare

The **Prepare** screen is where packs are weighed. Put together a **worksheet** of the mixes to weigh, check it, then press **Record Packs**. Every pack gets a number. The worksheet stays while the application is open, so you can look at another screen and come back to it.

### Put the worksheet together

Select where it comes from in **From**, at the top left.

- **Selected mixes**: select a **Mix** (type part of its name to find it), set how many **Batches**, and select **Plus half batch** for a half batch on top. Press **Add Mix**. Add as many mixes as you need. Adding a mix that is already on the worksheet changes its batches.
- **A product**: select a **Product**, type how many **Units** to make (pieces, or boxes for a box), and press **Plan**. TinapayanBMS calculates the mixes and batches those units take, as the Plan screen does. Select **Half batches** to plan a half batch where one is enough. The worksheet also gets any made ingredients the mixes need, such as a syrup, each weighed once.
- **A saved plan**: select a plan saved on the Plan screen, and press **Use Plan**. Its products are planned as they were saved, half batches or not. The packs are recorded as being for the plan's day.
- **A schedule's Batch Sheets**: select an approved Production Schedule (only those are offered, as nothing is weighed without one) and press **Use Batch Sheets**. The worksheet holds a batch for each of its Batch Sheets not weighed yet, titled with the sheet's number (*Pandesal Dough · batch 2 of 5 · BS-2026-0002*). **Print Batch Sheets** prints them, one to a page: the mix, the products and orders it serves, the allergens in the batch and the recipe version, and the ingredients in a table for each kit (each group: Main, Dry, Wet, …) with the target grams and each one's tolerance from TinapayanRMS, and blanks for the actual weight, the lot, the expiry and the initials, then the boxes and signatures down to the Line Lead's. Each pack Record Packs makes carries its sheet, and a sheet weighed is not offered again. A made ingredient the schedule's mixes take, such as an icing, has a Batch Sheet of its own (*Butter Icing · made ingredient · BS-2026-0123*), weighed once for the whole schedule.

The worksheet on the right shows each mix with its batches. Under each mix are its groups, as the mix is divided on the [Mixes](#15-mixes) screen, each with its grams for one batch and a table of its ingredients; an ingredient split between groups is in each of their tables with its part:

- **Per Batch (g)**: what goes into a whole batch's pack.
- **Total (g)**: across all the batches.

The line under the title counts the mixes and the packs they make: one pack for each group of each batch.

- **Remove Mix** takes the mix of the line you clicked off the worksheet.
- **Clear** empties the worksheet.

A made ingredient, such as a syrup, is divided as the mix it is made from is. An ingredient's grams moved to another group are scaled to how much of it is made: a syrup made in twice its mix's batch weighs twice the grams into each group.

A yellow note names any ingredient split into more grams than its recipe now has, which happens when its grams are cut in TinapayanRMS after it was split. Move grams back on the [Mixes](#15-mixes) screen, and the worksheet updates. The note also says when there are no groups to weigh into. A blue note shows anything the plan pointed out, such as a product whose recipe has no weight per piece yet.

### Record Packs

**Record Packs** asks first, then saves the packs. It is refused while the yellow note shows. Each pack gets the next number, which goes on its label. A half batch's packs hold half of every ingredient, split ones too. A pack's use-by is its group's hours after it was recorded; a group without hours makes packs that keep.

The worksheet then empties, a message gives the packs' numbers, and the **Print Preview** opens over the screen on the **weighing sheet**:

- **Weighing sheet**: each mix's groups, with the grams of every ingredient in a whole batch's pack and a half batch's, the numbers of the packs each makes, and when they are used by.
- **Labels**: one per pack, 21 to a page (3 across, 7 down the printed area), as A4 label sheets come; the margins in [Settings → Printing](#printing) line them up with the sheet. Each shows the pack's number and grams, its mix, its batch and group, when it was weighed, and its use-by.

Select between them in **Print**, at the top left of the preview. **Print** at the top right opens Windows' print window, where you select the printer and copies; **Export to PDF** saves the pages as a PDF file, named after the worksheet, the printout and the day. Its **✕** or **Esc** closes it. Both print on the paper in [Settings → Printing](#printing), with the business's heading. **Print** beside Record Packs opens the preview again for the packs recorded last, while the application stays open.

## 10. Batch Sheets

The **Batch Sheets** screen takes a Batch Sheet from the pre-weigh department to the line (SOP-PRD-001, steps 14–17): the Storekeepers' record of each kit, QA's check-weigh, the Production Supervisor's release, and the Line Lead's receipt. Each step is signed by someone selected from those holding its role in Settings → [Staff](#staff).

The list shows the sheets weighed on [Prepare](#9-prepare), with their step. **Show** selects which: **To do** (anything not yet received) to start with, **To weigh**, **To check**, **To release**, **To receive**, **Received** or **All**. Select a sheet to see, on the right, the allergens in its batch and its products' recipe versions, then its kits, a table each, one for each group the mix is divided into (Dry, Wet, …).

1. **Record each kit.** For each ingredient, type the **Actual** grams weighed (the difference from the target shows beside it, in orange when it is outside the ingredient's **Tolerance** from TinapayanRMS), the **Lot** it came from (a line from two lots names both) and its **Expiry**. Select the Storekeeper under **Weighed By**, and press **Record Kit**. The sheet is *To check* once every kit is recorded. A kit whose use is posted to pre-weigh's stock cards ([Stock](#12-stock) → **Usage**) is kept as it was.
2. **Check-weigh (QA, control C11).** Select who in QA checks it; whoever weighed one of its kits is not offered, as the person who weighs does not check-weigh. Press **Passed** when every ingredient is within its tolerance, from the right lot and expiry, labelled, and in the right kit: it is refused while a weight is outside its tolerance. Otherwise type what failed and press **Failed**: the sheet goes back to its Storekeeper, who corrects the kit and records it again, and QA checks it again.
3. **Release (Production Supervisor, control C12).** Once QA has passed it, select the Supervisor and press **Release to Line**: both kits go together.
4. **Received on the line (Line Lead).** Select the Line Lead and press **Received** once both kits are there, labelled and intact, and the wet kit still cold.

Once every Batch Sheet of a schedule is received, the schedule's orders are released by themselves (see [Orders](#6-orders)).

## 11. Daily Checks

The **Daily Checks** screen is the Daily Check Log (SOP-PRD-001, section 6). Select the day at the top right: today to start with.

Check each scale against its reference weight **before the shift**, and read each chiller **at the start of the shift and every few hours**.

- **Add a check**: select **Scale** or **Chiller**, the time, the scale or chiller's name, the reference weight (a scale) or the limit (a chiller), the reading, whether it was **Within**, and who checked it, then **Add**. Something not within its limit needs the action taken: a scale out of tolerance is not used (use another checked one and notify QA), and a chiller or material out of its limit goes to QA, with the material labelled HOLD.
- **Delete** removes a check entered by mistake, after asking.
- **Review the Day**: QA selects their name and presses it. From then on the day's checks are kept as they are.

## 12. Stock

The **Stock** screen keeps the **stock cards** of the pre-weigh department (SOP-PRD-001, section 5): one for each raw material, in grams, a line for each lot brought over, used, lost or adjusted, with its balance. The materials are TinapayanRMS's purchased ingredients, from the copy. The warehouse's stock, its deliveries and its purchases are in TinapayanMMS, which this screen asks (see [MMS Server](#mms-server)). It has five tabs along the top.

**Before the first use**, count what is on pre-weigh's shelf onto the cards: see *A lot no card has yet*, under Adjustments.

### Stock Cards

The list shows each material with what pre-weigh holds of it, and its earliest expiry: orange within a week of it, red once it is past. **Show** selects **In stock** (to start with) or **All materials**; the box beside it finds a material or a category.

Select a material to see, on the right:

- its **Lots**, earliest expiry first, as the procedure uses them;
- its **Stock Card**: each line's date, what it was (from the warehouse, used, a loss, …), the form it came from (a requisition's number), the lot and expiry, the grams in or out, the card's balance after it, and who posted it.

**Record a Loss**: a spill, a damaged container or material discarded (section 7). Select the lot, type the grams lost and why, select the Storekeeper who posts it and who in QA initials it, then press **Record Loss**. It is refused for more than the lot's card holds. A count that differs from a card is not a loss: it is a Stock Adjustment Request.

Nothing on a stock card is changed or deleted once it is posted: a mistake is put right by another line.

### Requirements

The **Material Requirement** (steps 5–6, controls C4 and C5): what a Production Schedule needs of each raw material, with pre-weigh counted against it and the warehouse's stock beside it.

1. **Calculate it.** Select a schedule (those whose current revision has no requirement yet) and the Production Planner, then press **Calculate**. It is numbered (MRQ-2026-0001) and lists each raw ingredient with the grams the schedule's whole batches need, made ingredients down to what they are made of, and its **Kit**: the groups the mixes weigh it in (Dry, Wet, …). A revised schedule's requirement is calculated again; the old one stays as it was.
2. **Count pre-weigh** on the shelf, not from the cards (C4): only what is in date on the production day and in good condition, the excess from earlier transfers included. Type the grams under **Pre-weigh Counted**, 0 for none, select the Storekeeper who counted, and press **Record Pre-weigh Count**. It can be recorded again. **Pre-weigh Card** shows what the cards hold of lots in date on that day. A count in **orange** differs from its card: raise a Stock Adjustment Request for it on the **Adjustments** tab.
3. **The warehouse** (C5) is read from TinapayanMMS as the requirement is calculated: what it has in date on the production day and has not promised to another requisition; what is promised to this schedule's own is counted as there for it. Nobody counts or types it here. **Read Again** asks once more, after a delivery there, or when MMS Server could not be reached. *Not in MMS* means TinapayanMMS has no item for the material: bring it in there first.
4. **Short**, in red, is what neither has: tell the P&W Officer, who purchases it in TinapayanMMS.

The list shows each requirement's schedule, production day and where it is: *To count*, *Warehouse not read*, how many are not in MMS, how many are short, or *Nothing short*.

### Adjustments

A **Stock Adjustment Request** (section 7) puts right a stock card whose count differs, without anyone writing the counted figure in.

1. **Raise** (a Storekeeper): select the lot counted, type the grams counted on the shelf, select who raises it and press **Raise**. It is numbered (SAR-2026-0001) with the card's balance as it is. It is refused when the count is what the card has.
2. **Investigate** (the Production Planner, with the Storekeeper): write the cause found and press **Record Cause**. If the material's condition is in doubt, QA labels it HOLD.
3. **Approve** or **Decline** (Upper Management): whoever raised or investigated it is not offered. Declined, the card stays as it is.
4. **Post** (a Storekeeper): once approved, the difference goes onto the lot's stock card as an *Adjustment*, with the request's number and cause.

**A lot no card has yet**, as in the first count of pre-weigh's shelf: select **New lot**, select the material, type the lot and expiry as its label has them, and the grams counted. Leave the expiry empty only for a material that has none, such as salt. It goes through the same steps, and posting it starts the lot's card.

The list shows each request's material, lot, difference and step; select one to take it through its next step.

### Requisitions

The **Material Requisition & Transfer** slip (steps 11–13, controls C9 and C10) brings what a schedule needs from the warehouse to pre-weigh. It is issued and counted in here, and approved and released in TinapayanMMS.

1. **Issue and Send** (the Production Planner): select an approved schedule whose requirement is calculated, type the shift if there is one, select who requests it and press **Issue and Send**. For each material it shows what is **Needed**, what pre-weigh's stock in date on the production day covers, with what is released to it and not counted in yet (**From Pre-weigh**), and what is asked **From the Warehouse**. Nothing is asked for a schedule that is not approved. TinapayanMMS gives it its number (MRS-2026-0001).
2. **The warehouse** approves it, or cuts or rejects it, and releases it, earliest expiry first (C9), all in TinapayanMMS on its Requisitions screen. **Approved** shows how much of each was approved, in orange when it is less than was asked for.
3. **Count In** (a Storekeeper, C10): the lots released show under **Released and Counted In** when the tab opens, or when you press **Refresh**. Count each in at pre-weigh: quantity, lot and expiry. Type what came under **Counted In** (what was released, to start with), select who counted it, and press **Count In**. What came goes onto pre-weigh's cards. What did not is told to TinapayanMMS as a draft return, for the warehouse to look into and post: until then neither application counts it as stock. More than was released cannot be counted in: settle it there and then.

Each slip's step:

| Step | What it waits for |
|---|---|
| *Not sent yet* | MMS Server could not be reached. It goes by itself the next time this tab opens with it on, or press **Send Again**. It is filed once, however often it is sent |
| *To approve* | Someone with the Approve right in TinapayanMMS |
| *To release* | The release, or the rest of it: some may be counted in already |
| *To count in* | A Storekeeper, here |
| *Done* | Nothing. A slip that pre-weigh's stock covers in full is done as it is issued. One the warehouse closed short says so, and another can be issued for the schedule |
| *Rejected* | You: it says why. Issue another, which cancels this one |
| *Cancelled* | Nothing |

- **Cancel Requisition** takes back one that nothing has been released against, asking why.
- **A revised schedule** needs its requirement and its requisition again. Sending the new one cancels the earlier one in TinapayanMMS, or closes it short there if something was already released against it: count those lots in. They are not asked for again.
- **If MMS Server cannot be reached**, an orange line says so, and what shows is as it last said.

### Usage

What the Batch Sheets used (step 14), for the Storekeepers to post to pre-weigh's stock cards the same day. Each Batch Sheet whose kits are recorded on [Batch Sheets](#10-batch-sheets) is listed with its lines: kit, ingredient, lot and expiry, and grams (the actual weighed, or the target when none was typed). Select who posts it at the top right, then press a sheet's **Post**: each line comes off its lot's pre-weigh card. A material with no expiry on its card, such as salt, is recorded on its kit with the expiry left empty. A lot that is not on pre-weigh's card, or has not the grams, refuses the whole sheet: count it, and raise a Stock Adjustment Request for the difference. Made ingredients are not listed: their own sheets' lines are what they are made of. What stays on the cards is the excess, kept for later batches and sudden orders.

Once a kit is posted, it is kept as it was: Record Kit on Batch Sheets refuses it.

## 13. Packs

The **Packs** screen shows the weighed packs, grouped by mix, a table for each. It reads them again each time you open the screen, and after every sync, so you also see what other computers changed.

- **Show** selects which packs are listed: **On hand** (the ones on the shelf, at first), **Used**, **Discarded**, or **All**.
- The line under **Packs** counts the packs on hand, and how many of them are expired or due soon.
- Each mix's heading says how many **complete batches** it has on hand: batches whose every pack is still on the shelf. A half batch counts as half. A batch with one pack used or discarded no longer counts.
- **Use by** is red, with *Expired*, once a pack on hand is past its use-by. It is yellow, with *Due soon*, in the last two hours before it. *Keeps* means the pack's group has no use-by.

Select a pack to see its details on the right: its batch and group, when it was weighed, the Batch Sheet it was weighed against (if it was), its use-by and its state, and the ingredients and grams it was weighed with. A pack keeps the grams it was weighed to, so when its mix's recipe has changed in TinapayanRMS since (or the mix is gone), a pack on hand says so in orange: check it against the recipe before it is used.

- **Use** marks the pack used.
- **Use Batch** marks the pack used together with every other pack of its batch still on hand, such as the Main, Dry and Wet packs mixed together.
- **Discard** marks the pack discarded. Type why in **Reason** first; it is kept with the pack.
- **Undo**, at the top, puts the packs the last Use, Use Batch or Discard changed back on hand.
- **Return to Stock** puts a used or discarded pack back on hand. Show **Used** or **Discarded** to find it.
- **Find** (**Ctrl+K**) opens a pack by the number on its label: type *#41*, or just *41*, and press **Enter**. A pack that is used or discarded shows with **All**.

If another computer changed a pack after your list was read, your change is refused: *"Another computer changed this pack since the list was read."* The list is read again, so it shows the other computer's change. Look, then try again if it is still needed.

## 14. Batches

The **Batches** screen shows the batches the products make (**Calculated**) and the batches you keep by name (**Saved**), and lays one out in its kits for as many batches as you need, to print as a kit sheet. It reads them again each time you open the screen, so a sync, or a mix divided on the Mixes screen, shows.

### Calculated

- **A batch** is a mix with what a product puts on top of it: *Sweet Dough + Ube Flavour* is the Sweet Dough with a product's ube flavour. Products that put in the same at the same grams share a batch, as the Plan screen shares a mix's batches between them; a product that adds nothing makes the mix's plain batch. When two batches add the same at different grams, their names say the grams (*Sweet Dough + Ube Flavour 100 g*). Only the products in production make batches, and a made ingredient is not one: Prepare weighs it by grams.
- **The list on the left** has every batch, by role (Dough, Filling, …) in TinapayanRMS's order, then by mix, each mix's plain batch first, with the products it is **Made For**. Type in the search box to find batches by name, role or product.
- **Click a batch** to lay it out on the right: its role, its grams a batch and its products, then a table for each kit, a kit being a component group (Main, Dry, Wet, …), with each ingredient's grams. Type how many **Batches** to lay out: whole ones, or a half on top, such as 2.5. The number is not kept.
- **Which kit a line goes in** is how the mix is divided on the [Mixes](#15-mixes) screen, add-ins included. **Change the kits on Mixes** opens the mix there.
- **Print Kit Sheet** opens the Print dialog on the kits, a table for each with a **Weighed** column to mark as each is weighed. A yellow note on the screen, and on the sheet, names any ingredient split into more grams than its recipe now has.

### Saved

The **Saved** tab keeps batches by name: a mix mixed at a multiple of itself, and the products that share it. *Sweet Dough for the rolls* might be the Sweet Dough twice over, shared by the plain, ube and cheese rolls. How much of it each product takes is for the day's orders to say.

- **The list on the left** has the saved batches by name, each with its mix and how many of the mix it is (*Sweet Dough × 2*). Click one to open it in the preview tab, double-click to keep its tab open, as on the [Mixes](#15-mixes) screen; press **Del**, or right-click it, to delete it, after it asks. **New Saved Batch** (the **+** above the list) starts one.
- **Mix**: select the mix a new batch is made of. Selecting it names the batch after the mix, until you type a name of your own, and clears any products you had selected for another mix. Once the batch is saved, its mix stays the one it was made with: start a new batch for another.
- **Mixes the Recipe**: how many of the mix's batches one of this batch is. 2 mixes the recipe twice over.
- **Products**: select the products that share the batch. Only products in production that use the mix are listed. A product is in one saved batch of a mix at most: one another batch holds says *in* that batch's name, and cannot be selected here.
- **A product that no longer uses the mix**, because its recipe changed in TinapayanRMS, stays selected and says *no longer uses it*, and a yellow note names it. **Save** is refused until you clear it.
- **Batches** lays the batch out for how many of it you are making, whole ones or a half on top; the number is not kept. Under it are the mix's kits, as on Calculated, then each product that puts something on top, with what it adds *per 1,000 g of Sweet Dough taken*, that is per one batch of the mix the product's share uses, and the kit each add-in is weighed into. Products that add nothing are named in the line above the kits, as taking it as it is.
- **Print Kit Sheet** opens the Print dialog on the kits and the products' shares, each with a **Weighed** column to mark.

**Save** keeps the name, the mix, the multiplier and the products selected; **Undo** and **Redo** take a change back and restore it, as on any record screen. If someone on another computer saved the same batch after you opened it, your Save is refused and says so: close the tab without saving, open the batch again, and make your changes again.

## 15. Mixes

The **Mixes** screen shows TinapayanRMS's mixes, from the copy, and how each mix's batch is divided into groups, one pack for each. It reads them again each time you open the screen, and after every sync.

- **The list on the left** has every mix in a folder for its role (Dough, Filling, Topping, …), with the grams in one batch. Type in the search box above it to find mixes by name or role. Click a folder's arrow to close or open it; the list remembers which you left closed. **Expand All** and **Collapse All** open or close every folder.
- **Click a mix** to open it in a tab beside the list, as on the [Groups](#16-groups) screen: it opens in the tab whose name is in *italics*, the preview tab, which the next mix you click takes over. **Double-click** a mix, or its tab, to keep its tab open. A tab with changes you have not saved has a dot after its name and stays open. Each mix has an address of its own, so **Back**, **Forward** and **Find** open it too.
- **In a mix's tab**, its role and grams a batch are at the top, then a card for each group it is weighed into, with the group's grams for one batch beside its name and its ingredients under it. A mix nobody has divided yet has everything in the first group.
- **Split** says *Part of 1,200 g* on an ingredient split between groups: the row holds only its part, and the ingredient is listed under each of its groups.

### Divide a batch into groups

What you change here is for **this mix only**. Sugar can go in Wet in a syrup and in Dry in a dough.

- **Move a whole ingredient**: select another group in its row's **Group** box.
- **Split an ingredient**: click its row, type the grams a batch to move in the **Move** box at the top, select the group after **g to**, and press **Move**. For example, with 1,200 g of sugar in Main, move 300 g to Wet: Main keeps 900 g and Wet gets 300 g. Leave the box empty to move all of it.
- **Restore it**: click any of an ingredient's rows and press **Recombine**. All of it goes back in the first group.

### Add-ins

A product can put something on top of a mix: Ube Pandesal adds ube flavour to Pandesal Dough, at its own grams. So can a made ingredient's recipe in TinapayanRMS. Under the groups, the **Add-ins** card lists what the products put on this mix, with who puts it in and how much a batch (*Ube Pandesal 30 g, Ube Roll 45 g*).

- **Select its group** in the add-in's **Group** box. An add-in is always weighed whole into its group, whatever grams a product puts in, so it cannot be split. Until you select one, it goes in the first group.
- **An add-in that is also one of the mix's own ingredients**, such as more sugar on a dough that has sugar already, goes with that ingredient: into the group holding its rest. Its row says *with the line*, and moving the mix's own ingredient moves it too.

Selecting an add-in's group is a change like any other, with its Undo, and **Save** keeps it with the rest of the mix's division. Prepare, the Batch Sheets and the [Batches](#14-batches) screen weigh it into that group.

Each change shows at once, and **Undo** (**Ctrl+Z**) and **Redo** (**Ctrl+Y**) take it back and restore it. Nothing is kept until you press **Save**, which saves the whole mix's division at once. If someone on another computer saved the same mix after you opened it, your Save is refused and says so, and your changes stay on the screen: note them, close the tab without saving, open the mix again to see what was saved, then make your changes again. Closing a tab, or the window, with changes you have not saved asks whether to save them.

When an ingredient is split, the grams you moved stay as you typed them, and the group holding the rest keeps whatever is left. If TinapayanRMS changes the recipe's 1,200 g of sugar to 1,300 g, Main gets 1,000 g and Wet still gets 300 g. If the recipe is cut below what you moved, a yellow note names the ingredient, and the mix cannot be weighed until you move grams back.

> The recipe itself cannot be changed here: its ingredients and grams are TinapayanRMS's. Change them in TinapayanRMS, then press **Sync** at the top right.

## 16. Groups

The **Groups** screen sets up the component groups that every mix's batch is divided into. Which ingredient goes in which group, and how much of it, is set mix by mix on the [Mixes](#15-mixes) screen.

The list on the left shows the groups in their order, and how long each one's packs keep (*Keeps* for packs that do not run out). Beside it, each group you open has a **tab** of its own, as in TinapayanRMS:

- **Click** a group to open it. It opens in the tab whose name is in *italics*, the preview tab, which the next group you click takes over, so clicking down the list does not leave a tab for each one. **Double-click** a group, or its tab, to keep its tab open.
- A tab with changes you have not saved has a dot after its name, and stays open when you click another group. Each tab keeps what is typed into it while another shows.
- Close a tab with its **✕**. If it has changes you have not saved, you are asked whether to save them first: **Yes** saves them, **No** discards them, **Cancel** keeps the tab open.
- Each group has an address of its own, so **Back** and **Forward** step through the groups you have opened, and **Find** opens one by name.

In a group's tab:

- **Name**: what the group is called on the screens and on the labels. Two groups cannot share a name.
- **Order**: where it comes among the others, smallest first, on the Mixes screen, the weighing sheet and the labels. The **first** group is where a mix's ingredients go until it is divided. A new group starts after the last one.
- **Use By (Hours)**: how long its packs keep once weighed, from 1 to 8,784 hours (a year). Leave it empty for packs that keep, such as a pack of dry ingredients. Its packs then show *Keeps*.

Press **Save** to keep the changes. **Undo** (**Ctrl+Z**) takes back the last change, and **Redo** (**Ctrl+Y**) restores it. If someone on another computer saved the same group after you opened it, your Save is refused and says so, and what you typed stays on the form: note it, close the tab without saving, open the group again to see what was saved, then make your change again.

In the list:

- **+** (New Group) adds a row at the bottom for the new group's name: type it and press **Enter**, then fill in the rest in its tab and press **Save**. **Esc** drops it.
- **Rename** a group in place: press **F2**, or click the selected group's name again, type the new name and press **Enter**. It is saved at once.
- **Right-click** a group for its menu: **Open**, **Rename** and **Delete**.
- **Delete** (or **Del**) removes the selected group, after asking, and closes its tab. It is refused while any mix has an ingredient moved into it: move those to another group on the Mixes screen first. Packs already weighed into a deleted group keep its name.

## 17. Products

The **Products** screen keeps what Production asks of an order for each product, as the order procedure (SOP-PRD-001) has it: how much notice it needs, how many the business can make in a day, and whether it is on QA's **High-Risk Product List**. The products themselves are TinapayanRMS's production-stage products, from the copy, so the list is the *current product list* an order is checked against: a product that is not on it cannot be accepted. A product is added or renamed in TinapayanRMS.

The list on the left shows the products in a folder for each of TinapayanRMS's categories, with a search over their names and categories. A product on the High-Risk Product List shows **High-risk**. A product with nothing set yet says so in its tab, and an order for it is only checked for being on the list. Products open in tabs, as groups do (see [Groups](#16-groups)): click for the preview tab, double-click to keep it, the dot for unsaved changes, **Back**, **Forward** and **Find**.

In a product's tab:

- **Minimum Notice (Hours)**: the fewest hours between an order reaching Production and its pickup or delivery. An order with less is refused until an alternative is agreed. Empty: no minimum.
- **Daily Maximum**: the most the business can make of it in a day, all accepted orders together. An order that would go over it cannot be accepted. Empty: no limit.
- **High-Risk Product**: cream puffs, chicken pies and other savory products, and anything else QA lists. Selected, QA's limits show:
  - **QA Daily Limit**: an order that takes the day over it is referred to QA, who decides before it is accepted.
  - **Hours to Customer**, **Held At**, **Chiller Space** and **Transport**: QA's other limits. An order's checks list them, for the Production Planner to check.
  - **For the Customer**: the storage and consume-by instruction, written on the acceptance for the store to give the customer.

Press **Save** to keep them. **Undo** and **Redo** work as in a group's tab. If someone on another computer saved the same product's rule after you opened it, your Save is refused, as a group's is.

## 18. Vim keys

If you would rather keep your hands on the keyboard, the application can be driven with keys like those of the Vim text editor, the same as TinapayanRMS's. They are off until you select **Vim keys** in [Settings](#4-settings) → **Keyboard**, and the setting is only for you, on this computer. While they are off, every key does what it always did.

With them on, the keys work in two modes. The mode shows at the top right of the window, before the time of the last sync:

- **NORMAL**: letters move around the application and run commands. They do not type.
- **INSERT**: what you type goes into the field or table cell, as usual.

Clicking a field or cell, tabbing into it, or selecting it by its label (**f**, below) puts you in INSERT, ready to type. **Esc** stops typing and goes back to NORMAL, keeping what you typed. In a picker with its list open, that Esc closes the list and restores what the picker had, as Esc does there with the keys off. The cursor stays in the field, but in NORMAL **Backspace** and **Delete** do not delete any more than letters type: click the field to type into it again.

**Ctrl+[** does everything Esc does, as in Vim, so you do not have to reach for the Esc key.

While a picker's list is open, **Ctrl+J** and **Ctrl+K** move down and up it, like the Down and Up arrows. **Ctrl+P** moves up too, as in Vim. (Vim's Ctrl+N belongs to the window, which opens a new window with it.)

- **Tab** takes you to the next field or cell still in INSERT, so just keep typing. Press **Esc** when you are done, and the letters move around again.
- In a small window that asks for a name or a Yes or No, the first Esc stops typing, and a second Esc closes the window. While such a window is open, **j** and **k** move between its buttons.

**Moving around**

- **j** and **k**: down and up. In a list or table that is a row. In a form, it is the next or previous field, like Tab and Shift+Tab.
- **h** and **l**: left and right. In a table that is a cell. In a list in folders, **h** closes a folder and **l** opens it. In a field, they move the cursor.
- **gg** and **G**: the first and last row.
- **0** and **$**: the first and last column of a table, or the start and end of a field.
- **J** and **K**: leave the list or table, for the control after it or before it.
- **gt** and **gT**: the next and previous screen down the activity bar, round from the last to the first. They pass over **Settings**, because in Settings they move through its own tabs instead.
- **H** and **L**: Back and Forward, like **Alt+Left** and **Alt+Right**.
- **/**: the search box of the list on screen.
- **f**: puts a small yellow label on everything you can click. Type a label to click its item. Esc takes the labels away.

**Typing and changing**

- **i** or **a**: start typing in the field or cell. **I** and **A** start at the beginning or end of a field. In a table, they start in the row's first or last column.
- **cc**: type over a field or cell. Its text is selected, so what you type replaces it.
- **o**: start a new line in a table, in the empty row at the bottom.
- **dd**: delete the table line under the cursor. In a list, it deletes the row, as the row's menu does, and asks first.
- **r**: rename the list row, as the row's menu does.
- **u**: undo. **Ctrl+R**: redo. While the Vim keys are on, Ctrl+R does not reload the window as it otherwise does; use **F5** for that.

**Calculations while you type**

While you are typing in a table cell or a field (INSERT), press **Ctrl+R**, then **=**. A bar opens at the bottom of the window with an **=** in it. Type a calculation and press **Enter**, and the answer goes into the cell, as if you had typed it. For example, **5*(2+3)** types **25**.

- Use **+** and **-**, **\*** to multiply, **/** to divide, **%** for the remainder, and brackets. Use a dot for decimals, as in **1.5**. Commas in figures such as **1,250** are fine.
- Division keeps the decimals: **7/2** is 3.5.
- In a number cell or box, the answer is rounded to the number of decimals that cell or box takes.
- If the calculation cannot be evaluated, for example **5*(2+3** with its closing bracket missing, the bar says why and stays open, so you can fix it. **Esc** closes the bar and leaves the cell as it was.

**Commands**

Type **:**, then a command, then **Enter**. A bar opens at the bottom of the window for it, and Esc closes it. Each command does what its button does, asking first where the button asks. A command can be shortened as long as it stays clear, as in **:w** for **:write**, **:del** and **:pa**.

| Command | What it does |
|---|---|
| **:w** | Saves the plan, saved batch, mix or group in the tab showing (Plan, Batches' Saved tab, Mixes, Groups) |
| **:new** | Starts a new plan (Plan), saved batch (Batches' Saved tab) or group (Groups) |
| **:delete** | Deletes the saved plan, saved batch or group in the tab showing, after asking |
| **:e** and a name | Opens the saved plan (Plan), saved batch (Batches' Saved tab), mix (Mixes) or group (Groups) with that name. Part of a name is enough. An exact name wins, then a name that starts with what you typed, then one that has it anywhere |
| **:print** | Opens the Print Preview: the order in the tab showing (Orders), the plan in the tab showing (Plan), the kit sheet of the batch selected or open (Batches, its Calculated and Saved tabs), or the packs Prepare recorded last |
| **:sync** | Syncs from TinapayanRMS |
| **:orders**, **:standing**, **:prepare**, **:sheets**, **:checks**, **:stock**, **:plan**, **:packs**, **:batches**, **:mixes**, **:groups**, **:products** | Shows that screen |
| **:settings** | Opens Settings |
| **:help** | Lists every key and command |

A command that cannot be used where you are says why in a bar at the bottom of the window, which goes at your next key or click, or after a few seconds.

**?** shows the keys for wherever you are, and the commands. **Esc**, **q** or **?** closes the list.

## 19. Troubleshooting

| What you see | What to do |
|---|---|
| "Could not sync from TinapayanRMS: Could not reach TinapayanRMS at …" | The screens keep working from the copy, as old as the time at the top right. To bring it up to date, check that the TinapayanRMS computer is on and someone is signed in to Windows on it, since the Recipe API runs only while someone is signed in. Then check the address in Settings, and press **Sync**. From another computer, check that the Recipe API was installed by an administrator, which lets the network in. |
| "Could not take sales orders from TinapayanSMS: Could not reach TinapayanSMS at …" | Check that the computer holding TinapayanSMS's data is on and its Sales Order API is running there, then the address in [Settings → Sales Order API](#sales-order-api). The orders already taken stay; the next sync takes what was missed. |
| "TinapayanSMS did not accept this computer" | Type the key TinapayanSMS's `Setup-SalesOrderApi.ps1` shows, on the computer holding its data, in Settings → Sales Order API. If it has no key yet, TinapayanSMS answers only its own computer: run that script there. |
| "Sales orders from TinapayanSMS need review: …" | An order Production already answered was changed or cancelled in TinapayanSMS. Compare the two and put the order right here manually (with **Change**, or by not accepting the replacement). |
| "Could not reach MMS Server at …" | Check that the computer MMS Server runs on is on, then the address in [Settings → MMS Server](#mms-server). Nothing is lost meanwhile: a requisition stays as *Not sent yet* |
| "MMS Server did not accept this computer's key" | The key was revoked or mistyped. Make another in TinapayanMMS's Settings → Connected Applications, and paste it into Settings → MMS Server on each computer |
| "MMS has no item in use for …" when sending a requisition | Bring the material in with **Import from TinapayanRMS** on TinapayanMMS's Items screen, then issue the requisition again |
| "MMS keeps these in another unit than TinapayanRMS: …" | The item's standard unit in TinapayanMMS has to be kilograms (kg) or grams (g). Put it right there, then issue the requisition again |
| "Never synced from TinapayanRMS", and the screens are empty | TinapayanBMS has not copied the recipes yet. Connect it in [Settings](#4-settings), then press **Sync**. |
| "TinapayanRMS did not accept the key" | Type the Recipe API's key in Settings exactly as it was set on the TinapayanRMS computer. |
| "What answered at … is not TinapayanRMS's Recipe API" | The address points at something else. Check the computer's name or address, and the `:5290`. |
| "Could not sync from TinapayanRMS: TinapayanRMS at … answered with an error (404)" | TinapayanRMS's Recipe API on its computer is older than this TinapayanBMS. Install the new one there, with TinapayanRMS's own `Install-RecipeApi.ps1`, in the `scripts` folder of its folder. |
| A recipe changed in TinapayanRMS does not show | Press **Sync** at the top right. |
| "That mix is no longer in the copy from TinapayanRMS" | The mix was removed from TinapayanRMS, and a sync since took it out of the copy. Select another mix. |
| "Could not reach the database" | TinapayanBMS's own database is not reachable. Check that PostgreSQL is running on the computer that holds it. On another computer, check that both are on the same network, which Windows on the one holding it has as **Private** (see [Use TinapayanBMS on several computers](#use-tinapayanbms-on-several-computers)). |
| "The database has been updated by a newer version of TinapayanBMS than this one…" | Another computer, or another copy, with a newer version has already updated the data, and this copy cannot use it. Nothing was changed. Install the newer version on this computer (see [What an update does](#what-an-update-does)). |
| "The database the application is set to use is not TinapayanBMS's…" | The application was pointed at another program's database, and left it alone. Ask your system administrator to check the database it is set to use. |
| The password is forgotten | Clear it, and the application asks for a new one. On the computer that holds the database, signed in to Windows as the application's user, open PowerShell, go to the TinapayanBMS folder, and run `powershell -ExecutionPolicy Bypass -File scripts\Reset-Password.ps1`. It asks first; answer **y**. The next time the application opens, or its window is locked, it asks you to set a new password. Nothing else changes, the auto-lock's minutes included. |
| "Too many attempts. Wait 30 seconds." | Five wrong passwords in a row make the next try wait half a minute. Check Caps Lock while you wait. |
| "Some ingredients are split into more than the recipe has" on Prepare | Its recipe was cut in TinapayanRMS after the ingredient was split. On the Mixes screen, select the ingredient in a group it was moved to and move grams back, or press **Recombine**. |
| "The printout could not be sent to the printer" | Check that the printer is on and connected, select it again in Windows' print window, and print again. The packs are already recorded: **Print** beside Record Packs on the Prepare screen opens the preview again, while the application stays open. |
| "Another computer changed this pack since the list was read" | Someone used, threw away or restored the pack on another computer first. The list now shows that; do the change again only if it is still needed. |
| "Another user saved … after you opened it, so your changes were not saved" | Someone saved the same plan, mix or group on another computer (or in another tab) first. Your changes stay on the screen: note them, close the tab without saving, open it again to see what was saved, then make them again. |
| "Specify why the pack is being discarded" | Type the reason in **Reason** under the pack, then press **Discard**. |
| Letters move round the screen or do things instead of typing, and the top right says NORMAL | The Vim keys are on. Click into the field, or press **i**, to type. To turn them off, clear **Vim keys** in [Settings](#4-settings). |
