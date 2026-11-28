# TinapayanBMS — User Manual

TinapayanBMS plans what to make, helps you weigh a mix's ingredients ahead of time, and keeps track of the packs. Each batch of a mix is weighed into a few packs, one for each **component group**, such as Main (flour, water, yeast), Dry and Wet. Each pack gets a label. The app remembers when it was weighed, when it should be used by, and whether it was used or thrown away.

The recipes come from **TinapayanRMS**, the shop's recipe and costing app. TinapayanBMS keeps a copy of them, and brings it up to date from TinapayanRMS when it opens and whenever you press **Sync**. So it keeps working when TinapayanRMS's PC is off. TinapayanBMS never changes a recipe. To change one, change it in TinapayanRMS, then sync.

## Contents

1. [Key ideas](#1-key-ideas)
2. [Getting around the app](#2-getting-around-the-app)
3. [First-time setup](#3-first-time-setup)
4. [Settings](#4-settings)
5. [Sync from TinapayanRMS](#5-sync-from-tinapayanrms)
6. [Plan](#6-plan)
7. [Prepare](#7-prepare)
8. [Packs](#8-packs)
9. [Mixes](#9-mixes)
10. [Groups](#10-groups)
11. [Vim keys](#11-vim-keys)
12. [Troubleshooting](#12-troubleshooting)

---

## 1. Key ideas

- **Mix**: a recipe from TinapayanRMS's Sub-Assemblies, such as Pandesal Dough, a filling or a topping, with the grams of each ingredient in one batch.
- **The copy**: TinapayanBMS's own copy of TinapayanRMS's mixes, ingredients and packaging, and its products with each one's recipe, packaging, price and cost. Every screen reads it. A sync replaces it with what TinapayanRMS has now. Every PC running TinapayanBMS shares the one copy.
- **Plan**: the products to make and how many of each. TinapayanBMS works out the mixes and batches they take, what to buy for them and what they sell for. Planning moved here from TinapayanRMS, whose Production Plan screen is gone.
- **Component group**: a part of a batch weighed into a pack of its own. TinapayanBMS starts with **Main**, **Dry** and **Wet**. You can rename them, add more, or delete them.
- **Dividing a mix**: on the [Mixes](#9-mixes) screen you choose, mix by mix, which ingredient goes into which group. One ingredient can be split between groups, for example 900 g of a batch's 1,200 g of sugar in Main and 300 g in Wet. Until a mix is divided, all its ingredients go in the first group, so it weighs as one pack a batch.
- **Pack**: one group of one batch of one mix, for example *Pandesal Dough, batch 1 of 2, Dry*. Its number is printed on its label.
- **Use-by**: how many hours a group's packs keep after weighing. A Wet pack might keep 12 hours, and a Dry one might have no limit.

## 2. Getting around the app

- **The window** opens in the middle of the screen the mouse pointer is on. Only one copy of TinapayanBMS opens on the PC at a time: opening it again brings the window that's open to the front. If it's open in another Windows sign-in on the PC, it says so and doesn't open.
- **The window doesn't zoom**: Ctrl with the mouse wheel, Ctrl with **+**, **-** or **0**, and a pinch on a touchpad leave it as it is. To make everything larger, change the scale in Windows' display settings.
- **The title bar**, along the top, has the shop's name on the left. On the right are when the copy of TinapayanRMS's recipes was made, **Sync** (see [Sync from TinapayanRMS](#5-sync-from-tinapayanrms)), **Back** and **Forward**, then **Minimize**, **Maximize** and **Close**. Drag the title bar by any empty part of it to move the window, drag it to the top of the screen or double-click it to make the window fill the screen, and right-click it for Windows' own window menu. While the window fills the screen, **Maximize** becomes **Restore Down**.
- **The activity bar**, the strip of icons down the left edge of the window, opens the screens: **Prepare**, **Plan**, **Packs**, **Mixes** and **Groups** from the top, and **Settings** (the gear) at the bottom. Hold the pointer over an icon to see its name. The screen showing has its icon darker, with a coloured line on its left. TinapayanBMS opens on **Prepare**.
- **Back and Forward** (the arrows at the top right, or **Alt+Left** and **Alt+Right**) move between the screens you've shown, Settings' tabs included, like a web browser.
- **Closing the window** closes the app. What you've saved is kept.

> **This version is being moved into a new window**, one screen at a time. Until a screen has moved, it says *Not here yet*: the previous version of TinapayanBMS still has it, and the sections below describe it as it was there.

## 3. First-time setup

1. **On the PC that holds the TinapayanRMS database**, turn on recipe sharing: see *Share the recipes with TinapayanBMS* in TinapayanRMS's user manual. It installs TinapayanRMS's **Recipe API**, a small program that runs in the background.
2. **Set up TinapayanBMS's database once.** Whoever looks after the shop's computers runs `scripts\Setup-Database.ps1` from the TinapayanBMS folder.
3. **Open TinapayanBMS**, press the gear at the bottom of the strip of icons down the window's left edge, and connect it to TinapayanRMS on the **Recipe API** tab (see [Settings](#4-settings)). **Save and Test** then syncs, so the screens fill with TinapayanRMS's recipes.
4. **Divide the mixes into groups.** Check the groups on the **Groups** screen (see [Groups](#10-groups)), then on the **Mixes** screen move each mix's ingredients into the groups they're weighed into (see [Mixes](#9-mixes)). A mix you haven't divided yet weighs as one pack a batch, in the first group.
5. **More than one PC?** All of them share one TinapayanBMS database, on the PC that holds it. Whoever looks after the shop's computers runs, from the TinapayanBMS folder:
   - on that PC, in an administrator PowerShell: `scripts\Setup-Network.ps1 -Server`. It opens the database to the shop's network (only to PCs on it, and with the password), and says the PC's name;
   - on each other PC: `scripts\Setup-Network.ps1 -Client -ServerHost` and that name. It asks for the database's password (the end of the `tinapayanbms` line in `%APPDATA%\postgresql\pgpass.conf` on the first PC), points TinapayanBMS there, and checks that it answers.

## 4. Settings

The gear at the bottom of the activity bar, down the window's left edge, opens **Settings**, with a tab for each part: **Recipe API** and **Keyboard**. Each Windows user keeps their own settings on each PC.

On the **Recipe API** tab:

- **Address**: where TinapayanRMS's Recipe API is.
  - On the PC that holds the TinapayanRMS database, it's `http://localhost:5290`.
  - On another PC, put that PC's name or network address in place of `localhost`, for example `http://office-pc:5290` or `http://192.168.1.20:5290`.
  - Left empty, it's `http://localhost:5290`.
- **Key**: leave it empty, unless the Recipe API was given a key. If it was, type the same key here.

Press **Save and Test**. The settings are saved, and TinapayanBMS asks TinapayanRMS whether it answers:

- *"Saved. TinapayanRMS answered at …"*: the connection works.
- *"Saved. Couldn't reach TinapayanRMS at …"*: the settings are saved, but nothing answered. See [Troubleshooting](#12-troubleshooting).

Then TinapayanBMS syncs from the address it now has. If that fails too, it says so in a red notice at the bottom right.

On the **Keyboard** tab, tick **Vim keys** to move round the app and run its commands from the keyboard (see [Vim keys](#11-vim-keys)). They're on as soon as you tick the box, and off as soon as you clear it. The choice is kept for you on this PC, so each person can have it their own way.

## 5. Sync from TinapayanRMS

The top right of the window says when the copy was last brought up to date, for example *Synced today, 7:42 AM · 84 mixes*. Before the first sync it says *Never synced from TinapayanRMS*.

- **When TinapayanBMS opens**, it syncs by itself, and again every half hour while it's open. The screens show the copy at once, then show what the sync brought once it's done.
- **The Sync button** (the two circling arrows at the top right, after the time of the last sync) syncs again: press it after changing a recipe in TinapayanRMS. While it syncs, the top right says *Syncing from TinapayanRMS…* and the button can't be pressed. Then it says what it copied, for example *"Synced from TinapayanRMS: 84 mixes, 120 ingredients and 69 products."*, and the screen showing reads the copy again.
- **A sync copies** every mix and its ingredients; every ingredient with its category (what a made ingredient is made from, and what a linked one is cut from); every ingredient and packaging material with its cost and what it's bought in, at its brand's price; and every product with its recipe, its packaging, its price and cost, and the Wastage % it's priced with.
- **If TinapayanRMS can't be reached**, the sync says why in a red notice at the bottom right, and the screens keep the copy they had. When it's the sync as TinapayanBMS opens, the notice shows once the window is open. Everything still works: only the copy is as old as the time at the top right says.

A mix or product taken out of TinapayanRMS is gone from the copy after the next sync. Packs already weighed from it keep what they were weighed with.

## 6. Plan

The **Plan** tab is the shop's production plan. It was TinapayanRMS's Production Plan screen, which moved here whole: the same batches, shared doughs, half batches and spare, the purchase requisition, what the plan sells for and earns, and what was made and left over. Its prices and costs are TinapayanRMS's, as of the last sync.

### The plan

- **Product** and **Units**: pick a product (type part of its name to find it), type how many to make (pieces, or boxes for a product sold by the box), and press **Add to Plan**. Add every product the day needs. The same product can be on two lines; their units are added together.
- **Pieces**: the pieces the units come to, for a product sold by the box.
- **Sales** and **Profit**: what the units sell for, with VAT, at the product's Current Price in TinapayanRMS, and what they earn over its base cost once the VAT is out. A product with no Current Price is counted at the selling price its costing works out, and a note under the table says so. The line under the table adds them up, with the profit margin.
- Click a line's **Units** to type a new number. **Remove** takes the selected line out; **Clear** empties the plan, after asking if it has changes not saved.
- **Make on**: the day the plan is for, saved with it. **No Day** takes it away, for a plan for any day.
- **Half batches**: rounds each mix up to the next half batch rather than a whole one, for a kitchen that can mix half a batch.
- **Made** and **Left Over**: once the plan is baked, type how many units were made, and how many were left over unsold, then **Save** the plan. Left Over can't be more than Made. Production Results adds them up.

The table stays as you left it, changes and all, when TinapayanBMS is closed and opened again on this PC. With nothing in it, the saved plan made for today opens by itself.

### The mixing sheet

On the right, under **Mixing Sheet**, the plan's mixes are worked out again as soon as anything changes:

- **Mix**: what to mix. A dough that several products use is mixed once, in batches enough for them all. A product that adds something of its own to a dough, such as a flavour, makes a mix of its own: *Sweet Dough + Ube Flavour*.
- **For**: the products it's for, and the pieces each takes.
- **Batches** and **Weight (g)**: the batches to mix and what they weigh.
- **Spare**: the pieces the batches make beyond the plan.
- **Made ingredients**, such as a custard or a syrup the mixes take, come last, with the grams to prepare.

Click the arrow beside a row to see what goes into it: each ingredient's grams in a batch and in all, or for a made ingredient, what it's made from.

**Use the spare** buttons, under the sheet, add a product's spare pieces to the plan: *30 Ube Roll* adds 30 Ube Rolls that the batches already being made have room for, so nothing more is mixed.

Notes in yellow say what couldn't be planned: a product whose recipe has no weight per piece or yield yet, for example. Fix it in TinapayanRMS, then sync.

### Purchase requisition

The **Purchase Requisition** tab lists what to buy for the plan: every purchased ingredient, made ingredients opened into what they're made of, then the packaging.

- **Needed** and **Unit**: how much, in grams for an ingredient, or pieces or metres for packaging.
- **Buy** and **Buy In**: whole purchase units to buy, such as *2 sack*. A material with no price in TinapayanRMS has none.
- **Cost**: what the amount needed costs, at its buffered cost.
- **Buy Cost**: what the whole units to buy cost, at their brand's price: the money to take to the market.

The line under the table adds up Cost and Buy cost.

### Production Results

The **Production Results** tab adds up every saved plan with **Made** typed in, by product category, in pieces: how many were planned and made, how far short they fell, and how many were left over. *Short by more than its Wastage %* marks a category that fell short by more than the Wastage % its products are priced with in TinapayanRMS: the wastage may be set too low. **Export to Excel** saves the table.

### Print and export

- **Print** opens the plan on paper: what to make with its sales and profit, the mixing sheet with what goes into each mix, the purchase requisition with its costs, and the notes. Pick the printer and paper on the left of the print window.
- **Export to Excel** saves the plan, the mixing sheet with each mix's ingredients, and the purchase requisition, as the tables show them, to a workbook, each on a sheet of its own.

### Saved plans

- **Save** keeps the plan under the **Name** typed, such as *Saturday*. With a saved plan open, it saves over it.
- **Save as New** keeps it as a new plan under the name typed, and leaves the open one as it was.
- **Plan** lists the saved plans, the newest first. Pick one and press **Open**: its products replace the plan's. If the plan on screen has changes not saved, TinapayanBMS asks first.
- **Delete** removes the open saved plan, after asking. Its products stay on screen.

The title over the products says which saved plan is open, with *(changed)* once it has changes not saved, or *New plan*.

If another PC saved the same plan after you opened it, your save is refused: open it again, then make the change.

### Weigh this plan

**Weigh this Plan** puts the mixing sheet on the **Prepare** tab's worksheet and shows it, ready to record. The packs are recorded as being for the plan's **Make on** day.

## 7. Prepare

The **Prepare** tab is where packs are weighed. Put together a **worksheet** of the mixes to weigh, check it, then press **Record Packs**. Every pack gets a number, and the weighing sheet and labels open for printing.

### Put the worksheet together

Pick where it comes from in **From**, at the top left, or press **Weigh this Plan** on the [Plan](#6-plan) tab.

- **Mixes I pick**: pick a **Mix** (type part of its name to find it), set how many **Batches**, and tick **and a half batch** for a half batch on top. Press **Add to Worksheet**. Add as many mixes as you need. Adding a mix that's already on the worksheet changes its batches.
- **A product**: pick a **Product**, type how many **Units** to make (pieces, or boxes for a box), and press **Plan**. TinapayanBMS works out the mixes and batches those units take, as the Plan tab does. Tick **Half batches** to plan a half batch where one is enough. The worksheet also gets any made ingredients the mixes need, such as a syrup, each weighed once.
- **A saved plan**: pick a plan saved on the Plan tab, and press **Use Plan**. Its products are planned as they were saved, half batches or not. The packs are recorded as being for the plan's day.

The worksheet on the right shows each mix with its batches. Under each mix are its groups, as the mix is divided on the [Mixes](#9-mixes) screen, each with its grams for one batch. Under each group are the ingredients, and an ingredient split between groups is under each of them with its part:

- **A batch (g)**: what goes into a whole batch's pack.
- **In all (g)**: across all the batches.

The line under the title counts the mixes and the packs they make: one pack for each group of each batch.

- **Remove Mix** takes the selected line's mix off the worksheet.
- **Clear** empties the worksheet.

A made ingredient, such as a syrup, is divided as the mix it's made from is. An ingredient's grams moved to another group are scaled to how much of it is made: a syrup made in twice its mix's batch weighs twice the grams into each group.

A yellow note names any ingredient split into more grams than its recipe now has, which happens when its grams are cut in TinapayanRMS after it was split. Move grams back on the [Mixes](#9-mixes) screen, and the worksheet updates. The note also says when there are no groups to weigh into. A blue note shows anything the plan pointed out, such as a product whose recipe has no weight per piece yet.

### Record Packs

**Record Packs** asks first, then saves the packs. It's refused while the yellow note shows. Each pack gets the next number, which goes on its label. A half batch's packs hold half of every ingredient, split ones too. A pack's use-by is its group's hours after it was recorded; a group without hours makes packs that keep.

The worksheet then empties, and the print window opens on the **weighing sheet**:

- **Weighing sheet**: each mix's groups, with the grams of every ingredient in a whole batch's pack and a half batch's, the numbers of the packs each makes, and when they're used by.
- **Labels**: one per pack, 21 to an A4 page (3 across, 7 down), as A4 label sheets come. Each shows the pack's number and grams, its mix, its batch and group, when it was weighed, and its use-by.

Switch between them with **Print** at the bottom of the window. Pick the printer, paper and copies on the left, and press **Print**. **Print** on the Prepare tab opens the same window again for the packs recorded last.

## 8. Packs

The **Packs** tab shows the weighed packs, grouped by mix. It reads them again each time you open the tab, or when you press **Refresh**, so you also see what other PCs changed.

- **Show** picks which packs are listed: **On hand** (the ones on the shelf, at first), **Used**, **Thrown away**, or **All**.
- The line under **Packs** counts the packs on hand, and how many of them are expired or due soon.
- Each mix's heading says how many **complete batches** it has on hand: batches whose every pack is still on the shelf. A half batch counts as half. A batch with one pack used or thrown away no longer counts.
- **Use by** is red, with *Expired*, once a pack on hand is past its use-by. It's yellow, with *Due soon*, in the last two hours before it. *Keeps* means the pack's group has no use-by.

Pick a pack to see its details on the right: its batch and group, when it was weighed, its use-by and its state, and the ingredients and grams it was weighed with.

- **Use** marks the pack used.
- **Use Batch** marks the pack used together with every other pack of its batch still on hand, such as the Main, Dry and Wet packs mixed together.
- **Discard** marks the pack thrown away. Type why in **Reason** first; it's kept with the pack.
- **Undo**, at the top, puts the packs the last Use, Use Batch or Discard changed back on hand.
- **Put Back** puts a used or thrown-away pack back on hand. Show **Used** or **Thrown away** to find it.

If another PC changed a pack after your list was read, your change is refused: *"Another PC changed this pack since the list was read."* The list is read again, so it shows the other PC's change. Look, then try again if it's still needed.

## 9. Mixes

The **Mixes** tab shows TinapayanRMS's mixes, from the copy, and how each mix's batch is divided into groups, one pack for each. It reads them again each time you open the tab, or when you press **Refresh**.

- **The list on the left** has every mix, under its role (Dough, Filling, Topping, …), with the grams in one batch. Type in the search box above it to find mixes by name or role.
- **Pick a mix** to see its ingredients on the right, under the group each one goes in, with the group's grams for one batch beside its name. A mix nobody has divided yet has everything in the first group.
- **Split** says *Part of 1,200 g* on an ingredient split between groups: the row holds only its part, and the ingredient is listed under each of its groups.

### Divide a batch into groups

What you change here is for **this mix only**. Sugar can go in Wet in a syrup and in Dry in a dough. Each change is saved at once.

- **Move a whole ingredient**: click its **Group** cell and pick a group.
- **Split an ingredient**: select it, type the grams a batch to move in the **Move** box under the list, pick the group, and press **Move**. For example, with 1,200 g of sugar in Main, move 300 g to Wet: Main keeps 900 g and Wet gets 300 g. Leave the box empty to move all of it.
- **Put it back**: select any of an ingredient's rows and press **Put Back Together**. All of it goes back in the first group.

When an ingredient is split, the grams you moved stay as you typed them, and the group holding the rest keeps whatever is left. If TinapayanRMS changes the recipe's 1,200 g of sugar to 1,300 g, Main gets 1,000 g and Wet still gets 300 g. If the recipe is cut below what you moved, a yellow note names the ingredient, and the mix can't be weighed until you move grams back.

> The recipe itself can't be changed here: its ingredients and grams are TinapayanRMS's. Change them in TinapayanRMS, then press **Sync** at the top right.

## 10. Groups

The **Groups** tab sets up the component groups that every mix's batch is divided into. Which ingredient goes in which group, and how much of it, is set mix by mix on the [Mixes](#9-mixes) screen.

The list shows the groups in their order, and how long each one's packs keep. Pick a group to change it in the form beside the list.

- **Name**: what the group is called on the screens and on the labels. Two groups can't share a name.
- **Order**: where it comes among the others, smallest first, on the Mixes screen, the weighing sheet and the labels. The **first** group is where a mix's ingredients go until it's divided.
- **Use by (hours)**: how long its packs keep once weighed, from 1 to 8,784 hours (a year). Leave it empty for packs that keep, such as a pack of dry ingredients. Its packs then show *Keeps*.

Press **Save** to keep the changes. Press **New** to empty the form for a new group, then **Save**.

**Delete** removes the picked group, after asking. It's refused while any mix has an ingredient moved into it: move those to another group on the Mixes screen first. Packs already weighed into a deleted group keep its name.

## 11. Vim keys

If you'd rather keep your hands on the keyboard, the app can be driven with keys like those of the Vim text editor, the same as TinapayanRMS's. They're off until you tick **Vim keys** in [Settings](#4-settings) → **Keyboard**, and the setting is only for you, on this computer. While they're off, every key does what it always did.

With them on, the keys work in two modes. The mode shows at the top right of the window, before the time of the last sync:

- **NORMAL**: letters move around the app and run commands. They don't type.
- **INSERT**: what you type goes into the field or table cell, as usual.

Clicking a field or cell, tabbing into it, or picking it by its label (**f**, below) puts you in INSERT, ready to type. **Esc** stops typing and goes back to NORMAL, keeping what you typed. In a picker with its list open, that Esc closes the list and puts back what the picker had, as Esc does there with the keys off. The cursor stays in the field, but in NORMAL **Backspace** and **Delete** don't rub out any more than letters type: click the field to type into it again.

**Ctrl+[** does everything Esc does, as in Vim, so you don't have to reach for the Esc key.

While a picker's list is open, **Ctrl+J** and **Ctrl+K** move down and up it, like the Down and Up arrows. **Ctrl+P** moves up too, as in Vim. (Vim's Ctrl+N belongs to the window, which opens a new window with it.)

- **Tab** takes you to the next field or cell still in INSERT, so just keep typing. Press **Esc** when you're done, and the letters move around again.
- In a small window that asks for a name or a Yes or No, the first Esc stops typing, and a second Esc closes the window. While such a window is open, **j** and **k** move between its buttons.

**Moving around**

- **j** and **k**: down and up. In a list or table that's a row. In a form, it's the next or previous field, like Tab and Shift+Tab.
- **h** and **l**: left and right. In a table that's a cell. In a list in folders, **h** closes a folder and **l** opens it. In a field, they move the cursor.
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
- **u**: undo. **Ctrl+R**: redo. While the Vim keys are on, Ctrl+R doesn't reload the window as it otherwise does; use **F5** for that.

**Working out a sum while you type**

While you're typing in a table cell or a field (INSERT), press **Ctrl+R**, then **=**. A bar opens at the bottom of the window with an **=** in it. Type a sum and press **Enter**, and the answer goes into the cell, as if you'd typed it. For example, **5*(2+3)** types **25**.

- Use **+** and **-**, **\*** to multiply, **/** to divide, **%** for the remainder, and brackets. Use a dot for decimals, as in **1.5**. Commas in figures such as **1,250** are fine.
- Division keeps the decimals: **7/2** is 3.5.
- In a number cell or box, the answer is rounded to the number of decimals that cell or box takes.
- If the sum can't be worked out, for example **5*(2+3** with its closing bracket missing, the bar says why and stays open, so you can fix it. **Esc** closes the bar and leaves the cell as it was.

**Commands**

Type **:**, then a command, then **Enter**. A bar opens at the bottom of the window for it, and Esc closes it. Each command does what its button does, asking first where the button asks. A command can be shortened as long as it stays clear, as in **:w** for **:write**, **:del** and **:pa**.

| Command | What it does |
|---|---|
| **:w** | Saves the plan (Plan) or the group (Groups) |
| **:new** | Clears the plan (Plan), or starts a new group (Groups) |
| **:delete** | Deletes the open saved plan or group, after asking |
| **:e** and a name | Opens the saved plan (Plan), mix (Mixes) or group (Groups) with that name. Part of a name is enough. An exact name wins, then a name that starts with what you typed, then one that has it anywhere |
| **:print** | Prints the plan (Plan), or the packs Prepare recorded last |
| **:sync** | Syncs from TinapayanRMS |
| **:prepare**, **:plan**, **:packs**, **:mixes**, **:groups** | Shows that screen |
| **:settings** | Opens Settings |
| **:help** | Lists every key and command |

A command that can't be used where you are says why in a bar at the bottom of the window, which goes at your next key or click, or after a few seconds.

**?** shows the keys for wherever you are, and the commands. **Esc**, **q** or **?** closes the list.

## 12. Troubleshooting

| What you see | What to do |
|---|---|
| "Couldn't sync from TinapayanRMS: Couldn't reach TinapayanRMS at …" | The screens keep working from the copy, as old as the time at the top right. To bring it up to date, check that the TinapayanRMS PC is on and someone is signed in to Windows on it, since the Recipe API runs only while someone is signed in. Then check the address in Settings, and press **Sync**. From another PC, check that the Recipe API was installed by an administrator, which lets the network in. |
| "Never synced from TinapayanRMS", and the screens are empty | TinapayanBMS hasn't copied the recipes yet. Connect it in [Settings](#4-settings), then press **Sync**. |
| "TinapayanRMS didn't accept the key" | Type the Recipe API's key in Settings exactly as it was set on the TinapayanRMS PC. |
| "What answered at … isn't TinapayanRMS's Recipe API" | The address points at something else. Check the PC's name or address, and the `:5290`. |
| "Couldn't sync from TinapayanRMS: TinapayanRMS at … answered with an error (404)" | TinapayanRMS's Recipe API on its PC is older than this TinapayanBMS. Install the new one there, with TinapayanRMS's own `Install-RecipeApi.ps1`, in the `scripts` folder of its folder. |
| A recipe changed in TinapayanRMS doesn't show | Press **Sync** at the top right. |
| "That mix is no longer in the copy from TinapayanRMS" | The mix was taken out of TinapayanRMS, and a sync since took it out of the copy. Pick another mix. |
| "Couldn't reach the database" | TinapayanBMS's own database isn't reachable. Check that PostgreSQL is running on the PC that holds it. On another PC, check that both are on the same private network, and run `scripts\Setup-Network.ps1 -Client` again (see [First-time setup](#3-first-time-setup)). |
| "The database is out of date for this version" | TinapayanBMS was updated, but its database wasn't. Run `scripts\Setup-Database.ps1` again. |
| "Some ingredients are split into more than the recipe has" on Prepare | Its recipe was cut in TinapayanRMS after the ingredient was split. On the Mixes screen, select the ingredient in a group it was moved to and move grams back, or press **Put Back Together**. |
| "The printout couldn't be sent to the printer" | Check that the printer is on and connected, pick it again in the print window, and print again. The packs are already recorded: **Print** on the Prepare tab opens the window again. |
| "Another PC changed this pack since the list was read" | Someone used, threw away or put back the pack on another PC first. The list now shows that; do the change again only if it's still needed. |
| "Another PC changed this plan since it was opened" | Someone saved or deleted the plan on another PC first. Open it again from **Plan**, then make the change. |
| "Say why the pack is being thrown away" | Type the reason in **Reason** under the pack, then press **Discard**. |
| Letters move round the screen or do things instead of typing, and the top right says NORMAL | The Vim keys are on. Click into the field, or press **i**, to type. To turn them off, clear **Vim keys** in [Settings](#4-settings). |
