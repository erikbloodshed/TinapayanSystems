# TinapayanBMS — User Manual

TinapayanBMS plans what to make, helps you weigh a mix's ingredients ahead of time, and keeps track of the packs. Each batch of a mix is weighed into a few packs, one for each **component group**, such as Main (flour, water, yeast), Dry and Wet. Each pack gets a label. The app remembers when it was weighed, when it should be used by, and whether it was used or thrown away.

The recipes come from **TinapayanRMS**, the shop's recipe and costing app. TinapayanBMS keeps a copy of them, and brings it up to date from TinapayanRMS when it opens and whenever you press **Sync**. So it keeps working when TinapayanRMS's PC is off. TinapayanBMS never changes a recipe. To change one, change it in TinapayanRMS, then sync.

## Contents

1. [Key ideas](#1-key-ideas)
2. [First-time setup](#2-first-time-setup)
3. [Settings](#3-settings)
4. [Sync from TinapayanRMS](#4-sync-from-tinapayanrms)
5. [Plan](#5-plan)
6. [Prepare](#6-prepare)
7. [Packs](#7-packs)
8. [Mixes](#8-mixes)
9. [Groups](#9-groups)
10. [Vim keys](#10-vim-keys)
11. [Troubleshooting](#11-troubleshooting)

---

## 1. Key ideas

- **Mix**: a recipe from TinapayanRMS's Sub-Assemblies, such as Pandesal Dough, a filling or a topping, with the grams of each ingredient in one batch.
- **The copy**: TinapayanBMS's own copy of TinapayanRMS's mixes, ingredients and packaging, and its products with each one's recipe, packaging, price and cost. Every screen reads it. A sync replaces it with what TinapayanRMS has now. Every PC running TinapayanBMS shares the one copy.
- **Plan**: the products to make and how many of each. TinapayanBMS works out the mixes and batches they take, what to buy for them and what they sell for. Planning moved here from TinapayanRMS, whose Production Plan screen is gone.
- **Component group**: a part of a batch weighed into a pack of its own. TinapayanBMS starts with **Main**, **Dry** and **Wet**. You can rename them, add more, or delete them.
- **Dividing a mix**: on the [Mixes](#8-mixes) screen you choose, mix by mix, which ingredient goes into which group. One ingredient can be split between groups, for example 900 g of a batch's 1,200 g of sugar in Main and 300 g in Wet. Until a mix is divided, all its ingredients go in the first group, so it weighs as one pack a batch.
- **Pack**: one group of one batch of one mix, for example *Pandesal Dough, batch 1 of 2, Dry*. Its number is printed on its label.
- **Use-by**: how many hours a group's packs keep after weighing. A Wet pack might keep 12 hours, and a Dry one might have no limit.

## 2. First-time setup

1. **On the PC that holds the TinapayanRMS database**, turn on recipe sharing: see *Share the recipes with TinapayanBMS* in TinapayanRMS's user manual. It installs TinapayanRMS's **Recipe API**, a small program that runs in the background.
2. **Set up TinapayanBMS's database once.** Whoever looks after the shop's computers runs `scripts\Setup-Database.ps1` from the TinapayanBMS folder.
3. **Open TinapayanBMS**, press the gear at the top right, and connect it to TinapayanRMS (see [Settings](#3-settings)). Closing Settings syncs, so the screens fill with TinapayanRMS's recipes.
4. **Divide the mixes into groups.** Check the groups on the **Groups** screen (see [Groups](#9-groups)), then on the **Mixes** screen move each mix's ingredients into the groups they're weighed into (see [Mixes](#8-mixes)). A mix you haven't divided yet weighs as one pack a batch, in the first group.
5. **More than one PC?** All of them share one TinapayanBMS database, on the PC that holds it. Whoever looks after the shop's computers runs, from the TinapayanBMS folder:
   - on that PC, in an administrator PowerShell: `scripts\Setup-Network.ps1 -Server`. It opens the database to the shop's network (only to PCs on it, and with the password), and says the PC's name;
   - on each other PC: `scripts\Setup-Network.ps1 -Client -ServerHost` and that name. It asks for the database's password (the end of the `tinapayanbms` line in `%APPDATA%\postgresql\pgpass.conf` on the first PC), points TinapayanBMS there, and checks that it answers.

## 3. Settings

The gear at the top right of the window opens **Settings**. Each PC keeps its own settings.

- **Address**: where TinapayanRMS's Recipe API is.
  - On the PC that holds the TinapayanRMS database, it's `http://localhost:5290`.
  - On another PC, put that PC's name or network address in place of `localhost`, for example `http://office-pc:5290` or `http://192.168.1.20:5290`.
  - Left empty, it's `http://localhost:5290`.
- **Key**: leave it empty, unless the Recipe API was given a key. If it was, type the same key here.

Press **Save and Test**. The settings are saved, and TinapayanBMS asks TinapayanRMS whether it answers:

- *"Saved. TinapayanRMS answered at …"*: the connection works.
- *"Saved. Couldn't reach TinapayanRMS at …"*: the settings are saved, but nothing answered. See [Troubleshooting](#11-troubleshooting).

When Settings closes, TinapayanBMS syncs from the address it now has.

Under **Keyboard**, tick **Vim keys** to move round the app and run its commands from the keyboard (see [Vim keys](#10-vim-keys)). They're on as soon as you tick the box, and off as soon as you clear it. The choice is kept for you on this PC, so each person can have it their own way.

## 4. Sync from TinapayanRMS

The top right of the window says when the copy was last brought up to date, for example *Synced today, 7:42 AM · 84 mixes*. Before the first sync it says *Never synced from TinapayanRMS*.

- **When TinapayanBMS opens**, it syncs by itself, and again every half hour while it's open. The screens show the copy at once, then show what the sync brought once it's done.
- **The Sync button** (the two circling arrows beside the gear) syncs again: press it after changing a recipe in TinapayanRMS. It says what it copied, for example *"Synced from TinapayanRMS: 84 mixes, 120 ingredients and 69 products."*
- **A sync copies** every mix and its ingredients; every ingredient with its category (what a made ingredient is made from, and what a linked one is cut from); every ingredient and packaging material with its cost and what it's bought in, at its brand's price; and every product with its recipe, its packaging, its price and cost, and the Wastage % it's priced with.
- **If TinapayanRMS can't be reached**, the sync says why, and the screens keep the copy they had. Everything still works: only the copy is as old as the time at the top right says.

A mix or product taken out of TinapayanRMS is gone from the copy after the next sync. Packs already weighed from it keep what they were weighed with.

## 5. Plan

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

## 6. Prepare

The **Prepare** tab is where packs are weighed. Put together a **worksheet** of the mixes to weigh, check it, then press **Record Packs**. Every pack gets a number, and the weighing sheet and labels open for printing.

### Put the worksheet together

Pick where it comes from in **From**, at the top left, or press **Weigh this Plan** on the [Plan](#5-plan) tab.

- **Mixes I pick**: pick a **Mix** (type part of its name to find it), set how many **Batches**, and tick **and a half batch** for a half batch on top. Press **Add to Worksheet**. Add as many mixes as you need. Adding a mix that's already on the worksheet changes its batches.
- **A product**: pick a **Product**, type how many **Units** to make (pieces, or boxes for a box), and press **Plan**. TinapayanBMS works out the mixes and batches those units take, as the Plan tab does. Tick **Half batches** to plan a half batch where one is enough. The worksheet also gets any made ingredients the mixes need, such as a syrup, each weighed once.
- **A saved plan**: pick a plan saved on the Plan tab, and press **Use Plan**. Its products are planned as they were saved, half batches or not. The packs are recorded as being for the plan's day.

The worksheet on the right shows each mix with its batches. Under each mix are its groups, as the mix is divided on the [Mixes](#8-mixes) screen, each with its grams for one batch. Under each group are the ingredients, and an ingredient split between groups is under each of them with its part:

- **A batch (g)**: what goes into a whole batch's pack.
- **In all (g)**: across all the batches.

The line under the title counts the mixes and the packs they make: one pack for each group of each batch.

- **Remove Mix** takes the selected line's mix off the worksheet.
- **Clear** empties the worksheet.

A made ingredient, such as a syrup, is divided as the mix it's made from is. An ingredient's grams moved to another group are scaled to how much of it is made: a syrup made in twice its mix's batch weighs twice the grams into each group.

A yellow note names any ingredient split into more grams than its recipe now has, which happens when its grams are cut in TinapayanRMS after it was split. Move grams back on the [Mixes](#8-mixes) screen, and the worksheet updates. The note also says when there are no groups to weigh into. A blue note shows anything the plan pointed out, such as a product whose recipe has no weight per piece yet.

### Record Packs

**Record Packs** asks first, then saves the packs. It's refused while the yellow note shows. Each pack gets the next number, which goes on its label. A half batch's packs hold half of every ingredient, split ones too. A pack's use-by is its group's hours after it was recorded; a group without hours makes packs that keep.

The worksheet then empties, and the print window opens on the **weighing sheet**:

- **Weighing sheet**: each mix's groups, with the grams of every ingredient in a whole batch's pack and a half batch's, the numbers of the packs each makes, and when they're used by.
- **Labels**: one per pack, 21 to an A4 page (3 across, 7 down), as A4 label sheets come. Each shows the pack's number and grams, its mix, its batch and group, when it was weighed, and its use-by.

Switch between them with **Print** at the bottom of the window. Pick the printer, paper and copies on the left, and press **Print**. **Print** on the Prepare tab opens the same window again for the packs recorded last.

## 7. Packs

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

## 8. Mixes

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

## 9. Groups

The **Groups** tab sets up the component groups that every mix's batch is divided into. Which ingredient goes in which group, and how much of it, is set mix by mix on the [Mixes](#8-mixes) screen.

The list shows the groups in their order, and how long each one's packs keep. Pick a group to change it in the form beside the list.

- **Name**: what the group is called on the screens and on the labels. Two groups can't share a name.
- **Order**: where it comes among the others, smallest first, on the Mixes screen, the weighing sheet and the labels. The **first** group is where a mix's ingredients go until it's divided.
- **Use by (hours)**: how long its packs keep once weighed, from 1 to 8,784 hours (a year). Leave it empty for packs that keep, such as a pack of dry ingredients. Its packs then show *Keeps*.

Press **Save** to keep the changes. Press **New** to empty the form for a new group, then **Save**.

**Delete** removes the picked group, after asking. It's refused while any mix has an ingredient moved into it: move those to another group on the Mixes screen first. Packs already weighed into a deleted group keep its name.

## 10. Vim keys

With **Vim keys** ticked in [Settings](#3-settings), the keyboard works much as it does in the Vim editor. They're off at first, and while they're off every key does what it always did.

The keys are in one of two **modes**, shown at the top right of the window:

- **NORMAL**: letters move round and act instead of typing.
- **INSERT**: every key types, as usual.

Clicking into a field or a cell, or pressing **i**, switches to INSERT. **Esc** switches back to NORMAL and keeps what you typed. Half of a two-key command typed so far, such as **g**, shows beside the mode. Closing Settings puts you back where you were, in the mode you were in.

### Moving round

| Key | In a table | In a form |
|---|---|---|
| **j**, **k** | Down a row, up a row | Next field, previous field, as Tab and Shift+Tab |
| **h**, **l** | Left a cell, right a cell | Caret left, right (on a tab: the tab before, the next tab) |
| **gg**, **G** | First row, last row | |
| **0**, **$** | First column, last column | Caret to the start, to the end |
| **J**, **K** | Leave the table, for the next control or the one before | Next control, previous control |

In a list you pick from, such as the mixes on the Mixes screen, moving to a row picks it, as clicking it does: **j**, **k**, **gg**, **G** and a row's **f** label all open that row.

Anywhere:

- **gt** and **gT**: the next screen, the screen before.
- **f**: puts a label of a letter or two on everything you can click, rows included. Type a label to click it.
- **/**: goes to the screen's search box (the Mixes screen's mixes).
- **?**: lists every key that works where you are.
- **Ctrl+N** and **Ctrl+P**: down and up an open dropdown list.

### Typing

| Key | In a table | In a field |
|---|---|---|
| **i** | Type in the cell, from its start | Type at the caret |
| **a** | Type in the cell, from its end | Type after the caret |
| **I** | Type in the row's first column | Type at the start |
| **A** | Type in the row's last column | Type at the end |
| **cc** | Type over the cell | Type over the field |

In a table, INSERT carries on from cell to cell (Tab, Enter, an arrow key) until you press **Esc**.

**Ctrl+R =** while typing works out a sum: type it, such as `5*(2+3)` or `1,250/4`, and press **Enter** to type the answer. It knows `+ - * /`, `%` for the remainder, and brackets. `7/2` is 3.5.

### Commands

Press **:**, type a command, and press **Enter**. Each one does what its button does, asking first where the button asks. A command can be shortened, for example **:w** for **:write**.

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

A command that can't be used where you are says why at the bottom of the window.

## 11. Troubleshooting

| What you see | What to do |
|---|---|
| "Couldn't sync from TinapayanRMS: Couldn't reach TinapayanRMS at …" | The screens keep working from the copy, as old as the time at the top right. To bring it up to date, check that the TinapayanRMS PC is on and someone is signed in to Windows on it, since the Recipe API runs only while someone is signed in. Then check the address in Settings, and press **Sync**. From another PC, check that the Recipe API was installed by an administrator, which lets the network in. |
| "Never synced from TinapayanRMS", and the screens are empty | TinapayanBMS hasn't copied the recipes yet. Connect it in [Settings](#3-settings), then press **Sync**. |
| "TinapayanRMS didn't accept the key" | Type the Recipe API's key in Settings exactly as it was set on the TinapayanRMS PC. |
| "What answered at … isn't TinapayanRMS's Recipe API" | The address points at something else. Check the PC's name or address, and the `:5290`. |
| "Couldn't sync from TinapayanRMS: TinapayanRMS at … answered with an error (404)" | TinapayanRMS's Recipe API on its PC is older than this TinapayanBMS. Install the new one there: `scripts\Install-RecipeApi.ps1` in the TinapayanRMS folder. |
| A recipe changed in TinapayanRMS doesn't show | Press **Sync** at the top right. |
| "That mix is no longer in the copy from TinapayanRMS" | The mix was taken out of TinapayanRMS, and a sync since took it out of the copy. Pick another mix. |
| "Couldn't reach the database" | TinapayanBMS's own database isn't reachable. Check that PostgreSQL is running on the PC that holds it. On another PC, check that both are on the same private network, and run `scripts\Setup-Network.ps1 -Client` again (see [First-time setup](#2-first-time-setup)). |
| "The database is out of date for this version" | TinapayanBMS was updated, but its database wasn't. Run `scripts\Setup-Database.ps1` again. |
| "Some ingredients are split into more than the recipe has" on Prepare | Its recipe was cut in TinapayanRMS after the ingredient was split. On the Mixes screen, select the ingredient in a group it was moved to and move grams back, or press **Put Back Together**. |
| "The printout couldn't be sent to the printer" | Check that the printer is on and connected, pick it again in the print window, and print again. The packs are already recorded: **Print** on the Prepare tab opens the window again. |
| "Another PC changed this pack since the list was read" | Someone used, threw away or put back the pack on another PC first. The list now shows that; do the change again only if it's still needed. |
| "Another PC changed this plan since it was opened" | Someone saved or deleted the plan on another PC first. Open it again from **Plan**, then make the change. |
| "Say why the pack is being thrown away" | Type the reason in **Reason** under the pack, then press **Discard**. |
| Letters move round the screen or do things instead of typing, and the top right says NORMAL | The Vim keys are on. Click into the field, or press **i**, to type. To turn them off, clear **Vim keys** in [Settings](#3-settings). |
