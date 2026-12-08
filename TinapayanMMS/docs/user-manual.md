# TinapayanMMS User Manual

TinapayanMMS keeps the warehouse's raw materials: what comes in from suppliers, what production asks for, what's
released to it and what comes back, and what's on each shelf, by lot and expiry. This manual explains each screen and
how to do the everyday jobs. It doesn't assume any technical knowledge.

> **The app is being built a part at a time.** This manual describes what's in the app now; each part is added here as
> it arrives.

## 1. Key ideas

- **Items** are the materials the warehouse keeps: flour, sugar, butter, eggs, packaging. Each has a code and a name.
- **Units.** Every item is counted in one unit, its **standard unit** (for flour, kg). It may also be bought in a
  **purchasing unit** (a sack, which is 25 kg) and issued in an **issuing unit**. You can type a quantity in any of an
  item's units; the app turns it into the standard unit for you, and keeps what you typed.
- **Locations** are where stock is kept (the Warehouse, the Chiller, the Freezer), and **sublocations** the shelf or
  bin within one.
- **Lots.** Every delivery's material is kept as a lot, with its expiry date. Materials are released earliest expiry
  first, and nothing past its date is ever released.
- **Forms.** Everything that moves stock is a numbered form: a receipt (RR), a release (MIS), a return (RTS), a wastage
  report (WR), an adjustment (ADJ), a count sheet (CS), a transfer (ST). A form you've posted can't be changed; a
  mistake is put right by another form.
- **Approvals.** A purchase order, a requisition, an adjustment and a wastage report wait for someone with the right to
  approve them, and nobody can approve their own.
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
- **If the app says it can't reach MMS Server**, the office PC may be off or the network down. Click **Try Again** once
  it's back.
- **Changes show by themselves.** What someone saves on another PC appears on yours without refreshing: a list updates
  as you look at it. A form you're typing into keeps what you typed; if the record was changed meanwhile, its **Save**
  says so, and you open it again to see what was saved.
- **What you see depends on your rights.** A screen you have no right to see isn't on the bar down the left.

## 3. Settings

Click the gear at the bottom of the bar down the left.

### My Account

Who you're signed in as. To change your password, type your **Current Password**, then the **New Password** twice, and
click **Change Password**.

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

Click **Save**. MMS always keeps at least one active administrator.

### Server (administrators only)

- **Signed In**: who is signed in, on which PC, and when they were last active. **End** signs that window out at its next
  step.
- **Signing In**: how many hours a sign-in lasts before the password is asked for again, and after how many idle minutes
  a window locks itself (0 for never). Click **Save**.
- **Backups**: MMS Server backs the data up before every update. **Back Up Now** takes one at once. Backups are kept on
  the office PC.
