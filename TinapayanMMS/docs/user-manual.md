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
