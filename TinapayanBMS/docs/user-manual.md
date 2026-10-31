# TinapayanPreweigh — User Manual

TinapayanPreweigh helps you weigh a mix's ingredients ahead of time and keep track of the packs. Each batch of a mix is weighed into a few packs, one for each **component group**, such as Main (flour, water, yeast), Dry and Wet. Each pack gets a label. The app remembers when it was weighed, when it should be used by, and whether it was used or thrown away.

The recipes come from **TinapayanRMS**, the shop's recipe and costing app. Preweigh never changes a recipe. To change one, change it in TinapayanRMS.

## Contents

1. [Key ideas](#1-key-ideas)
2. [First-time setup](#2-first-time-setup)
3. [Settings](#3-settings)
4. [Prepare](#4-prepare)
5. [Packs](#5-packs)
6. [Mixes](#6-mixes)
7. [Groups](#7-groups)
8. [Troubleshooting](#8-troubleshooting)

---

## 1. Key ideas

- **Mix**: a recipe from TinapayanRMS's Sub-Assemblies, such as Pandesal Dough, a filling or a topping, with the grams of each ingredient in one batch.
- **Component group**: a part of a batch weighed into a pack of its own. Preweigh starts with **Main**, **Dry** and **Wet**. You can rename them, add more, or delete them.
- **Pack**: one group of one batch of one mix, for example *Pandesal Dough, batch 1 of 2, Dry*. Its number is printed on its label.
- **Use-by**: how many hours a group's packs keep after weighing. A Wet pack might keep 12 hours, and a Dry one might have no limit.

## 2. First-time setup

1. **On the PC that holds the TinapayanRMS database**, turn on recipe sharing: see *Share the recipes with TinapayanPreweigh* in TinapayanRMS's user manual. It installs TinapayanRMS's **Recipe API**, a small program that runs in the background.
2. **Set up Preweigh's database once.** Whoever looks after the shop's computers runs `scripts\Setup-Database.ps1` from the TinapayanPreweigh folder.
3. **Open TinapayanPreweigh**, press the gear at the top right, and connect it to TinapayanRMS (see [Settings](#3-settings)).
4. **Put the ingredients in groups.** On the **Groups** screen, give each ingredient category a group, then give the odd ingredient a group of its own (see [Groups](#7-groups)). Until an ingredient has one, it shows as *Unassigned*.

## 3. Settings

The gear at the top right of the window opens **Settings**. Each PC keeps its own settings.

- **Address**: where TinapayanRMS's Recipe API is.
  - On the PC that holds the TinapayanRMS database, it's `http://localhost:5290`.
  - On another PC, put that PC's name or network address in place of `localhost`, for example `http://office-pc:5290` or `http://192.168.1.20:5290`.
  - Left empty, it's `http://localhost:5290`.
- **Key**: leave it empty, unless the Recipe API was given a key. If it was, type the same key here.

Press **Save and Test**. The settings are saved, and Preweigh asks TinapayanRMS whether it answers:

- *"Saved. TinapayanRMS answered at …"*: the connection works.
- *"Saved. Couldn't reach TinapayanRMS at …"*: the settings are saved, but nothing answered. See [Troubleshooting](#8-troubleshooting).

## 4. Prepare

The **Prepare** tab is where packs are weighed. Put together a **worksheet** of the mixes to weigh, check it, then press **Record Packs**. Every pack gets a number, and the weighing sheet and labels open for printing.

### Put the worksheet together

Pick where it comes from in **From**, at the top left.

- **Mixes I pick**: pick a **Mix** (type part of its name to find it), set how many **Batches**, and tick **and a half batch** for a half batch on top. Press **Add to Worksheet**. Add as many mixes as you need. Adding a mix that's already on the worksheet changes its batches.
- **A product**: pick a **Product**, type how many **Units** to make (pieces, or boxes for a box), and press **Plan**. TinapayanRMS works out the mixes and batches those units take, as its Production Plan screen does. Tick **Half batches** to let it plan a half batch where one is enough. The worksheet also gets any made ingredients the mixes need, such as a syrup, each weighed once.
- **A saved Production Plan**: pick a plan saved on TinapayanRMS's Production Plan screen, and press **Use Plan**. Its products are planned as they were saved, half batches or not. The packs are recorded as being for the plan's day.

The worksheet on the right shows each mix with its batches. Under each mix are its groups, each with its grams for one batch, and under each group the ingredients:

- **A batch (g)**: what goes into a whole batch's pack.
- **In all (g)**: across all the batches.

The line under the title counts the mixes and the packs they make: one pack for each group of each batch.

- **Remove Mix** takes the selected line's mix off the worksheet.
- **Clear** empties the worksheet.

A yellow note names any ingredient that has no group yet. Give it one on the [Groups](#7-groups) or [Mixes](#6-mixes) screen, and the worksheet updates. A blue note shows anything TinapayanRMS pointed out while planning, such as a product it has no recipe for.

### Record Packs

**Record Packs** asks first, then saves the packs. It's refused while any ingredient on the worksheet has no group. Each pack gets the next number, which goes on its label. A half batch's packs hold half of every ingredient. A pack's use-by is its group's hours after it was recorded; a group without hours makes packs that keep.

The worksheet then empties, and the print window opens on the **weighing sheet**:

- **Weighing sheet**: each mix's groups, with the grams of every ingredient in a whole batch's pack and a half batch's, the numbers of the packs each makes, and when they're used by.
- **Labels**: one per pack, 21 to an A4 page (3 across, 7 down), as A4 label sheets come. Each shows the pack's number and grams, its mix, its batch and group, when it was weighed, and its use-by.

Switch between them with **Print** at the bottom of the window. Pick the printer, paper and copies on the left, and press **Print**. **Print** on the Prepare tab opens the same window again for the packs recorded last.

## 5. Packs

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

## 6. Mixes

The **Mixes** tab shows TinapayanRMS's mixes, and which pack each of a mix's ingredients is weighed into. It reads the mixes again each time you open the tab, or when you press **Refresh**.

- **The list on the left** has every mix, under its role (Dough, Filling, Topping, …), with the grams in one batch.
- **Pick a mix** to see its ingredients on the right, under the group each one goes in, with the group's grams for one batch beside its name. Ingredients without a group are listed last, under **Unassigned**, and a yellow note names them. A mix can't be weighed while any of its ingredients is Unassigned.
- **From** says where an ingredient's group comes from:
  - *This mix*: it was picked for this mix only.
  - *The ingredient*: the ingredient goes in that group in every mix.
  - *Its category*: every ingredient in its category goes in that group.
  - *Nothing yet*: it has no group.

### Pick an ingredient's group

Click an ingredient's **Group** cell and pick a group from the list. It's saved at once, for **this mix only**. The same ingredient in another mix keeps its own group. For example, sugar can go in Wet in a syrup and in Dry in a dough.

If you pick the group the ingredient would get anyway, from the ingredient or its category, Preweigh doesn't keep a separate choice for this mix. The ingredient then follows any later change to its group.

To undo a choice made for this mix, select the ingredient and press **Use Ingredient's Group**. It goes back to the group its ingredient or category gives it, or to Unassigned if neither gives one.

> The recipe itself can't be changed here: its ingredients and grams are TinapayanRMS's. Change them in TinapayanRMS, then press **Refresh**.

## 7. Groups

The **Groups** tab sets up the component groups, and which group each ingredient goes in. Give a group to each of TinapayanRMS's ingredient categories first, since one choice covers all the ingredients in it. Then give a group of its own to any ingredient that belongs somewhere else.

An ingredient goes in the first group it finds among:

1. the group picked for it in that one mix, on the [Mixes](#6-mixes) screen;
2. its own group, on this screen;
3. its category's group, on this screen.

With none of these, it's *Unassigned*.

### The groups

The list at the top left shows the groups in their order, and how long each one's packs keep. Pick a group to change it in the form beside the list.

- **Name**: what the group is called on the screens and on the labels. Two groups can't share a name.
- **Order**: where it comes among the others, smallest first, on the Mixes screen, the weighing sheet and the labels.
- **Use by (hours)**: how long its packs keep once weighed, from 1 to 8,784 hours (a year). Leave it empty for packs that keep, such as a pack of dry ingredients. Its packs then show *Keeps*.

Press **Save** to keep the changes. Press **New** to empty the form for a new group, then **Save**.

**Delete** removes the picked group, after asking. It's refused while a category, an ingredient or a mix's ingredient is still in it: put those in another group first. Packs already weighed into a deleted group keep its name.

### Categories

The list at the bottom left has TinapayanRMS's ingredient categories, with how many ingredients each one holds. Click a category's **Group** cell and pick a group: it's saved at once. Its ingredients go in that group, unless one has a group of its own. Pick **No group** to take the category's group away.

### Ingredients

The list on the right has TinapayanRMS's ingredients.

- **Own group**: click it to give the ingredient a group of its own, whatever its category. It's saved at once. **Its category's** takes the ingredient's own group away again.
- **Goes in**: the group it's weighed into, or *Unassigned*.
- **From**: whether that's *The ingredient*'s own group or *Its category*'s.
- **Own in**: how many mixes pick a different group for it on the Mixes screen.

Type in the search box to find ingredients by name or category. Tick **Unassigned only** to see just the ingredients that still need a group. The count at the top right says how many are left.

## 8. Troubleshooting

| What you see | What to do |
|---|---|
| "Couldn't reach TinapayanRMS at …" | Check that the TinapayanRMS PC is on and someone is signed in to Windows on it, since the Recipe API runs only while someone is signed in. Then check the address in Settings. From another PC, check that the Recipe API was installed by an administrator, which lets the network in. |
| "TinapayanRMS didn't accept the key" | Type the Recipe API's key in Settings exactly as it was set on the TinapayanRMS PC. |
| "What answered at … isn't TinapayanRMS's Recipe API" | The address points at something else. Check the PC's name or address, and the `:5290`. |
| "Couldn't reach the database" | Preweigh's own database isn't reachable. Check that PostgreSQL is running on the PC that holds it. |
| "The database is out of date for this version" | Preweigh was updated, but its database wasn't. Run `scripts\Setup-Database.ps1` again. |
| "Some ingredients have no group" on Prepare | Give each ingredient it names a group: its category's on the Groups screen, its own there, or one for that mix on the Mixes screen. |
| "The printout couldn't be sent to the printer" | Check that the printer is on and connected, pick it again in the print window, and print again. The packs are already recorded: **Print** on the Prepare tab opens the window again. |
| "Another PC changed this pack since the list was read" | Someone used, threw away or put back the pack on another PC first. The list now shows that; do the change again only if it's still needed. |
| "Say why the pack is being thrown away" | Type the reason in **Reason** under the pack, then press **Discard**. |
