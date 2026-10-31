# TinapayanPreweigh — User Manual

TinapayanPreweigh helps you weigh a mix's ingredients ahead of time and keep track of the packs. Each batch of a mix is weighed into a few packs, one for each **component group**, such as Main (flour, water, yeast), Dry and Wet. Each pack gets a label. The app remembers when it was weighed, when it should be used by, and whether it was used or thrown away.

The recipes come from **TinapayanRMS**, the shop's recipe and costing app. Preweigh never changes a recipe. To change one, change it in TinapayanRMS.

> This version connects to TinapayanRMS and shows its mixes split into groups. The screens for weighing and for the packs are on their way, and this manual will describe them as they arrive.

## Contents

1. [Key ideas](#1-key-ideas)
2. [First-time setup](#2-first-time-setup)
3. [Settings](#3-settings)
4. [Mixes](#4-mixes)
5. [Troubleshooting](#5-troubleshooting)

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
4. **Put the ingredients in groups.** On the **Mixes** screen, pick a group for each of a mix's ingredients (see [Mixes](#4-mixes)). Until an ingredient has one, it shows as *Unassigned*.

## 3. Settings

The gear at the top right of the window opens **Settings**. Each PC keeps its own settings.

- **Address**: where TinapayanRMS's Recipe API is.
  - On the PC that holds the TinapayanRMS database, it's `http://localhost:5290`.
  - On another PC, put that PC's name or network address in place of `localhost`, for example `http://office-pc:5290` or `http://192.168.1.20:5290`.
  - Left empty, it's `http://localhost:5290`.
- **Key**: leave it empty, unless the Recipe API was given a key. If it was, type the same key here.

Press **Save and Test**. The settings are saved, and Preweigh asks TinapayanRMS whether it answers:

- *"Saved. TinapayanRMS answered at …"*: the connection works.
- *"Saved. Couldn't reach TinapayanRMS at …"*: the settings are saved, but nothing answered. See [Troubleshooting](#5-troubleshooting).

## 4. Mixes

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

## 5. Troubleshooting

| What you see | What to do |
|---|---|
| "Couldn't reach TinapayanRMS at …" | Check that the TinapayanRMS PC is on and someone is signed in to Windows on it, since the Recipe API runs only while someone is signed in. Then check the address in Settings. From another PC, check that the Recipe API was installed by an administrator, which lets the network in. |
| "TinapayanRMS didn't accept the key" | Type the Recipe API's key in Settings exactly as it was set on the TinapayanRMS PC. |
| "What answered at … isn't TinapayanRMS's Recipe API" | The address points at something else. Check the PC's name or address, and the `:5290`. |
| "Couldn't reach the database" | Preweigh's own database isn't reachable. Check that PostgreSQL is running on the PC that holds it. |
| "The database is out of date for this version" | Preweigh was updated, but its database wasn't. Run `scripts\Setup-Database.ps1` again. |
