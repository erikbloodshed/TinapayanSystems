# 0023. Lots and expiry, released earliest expiry first

**Status:** Superseded by ADR 0049 on 2026-12-19: stock is kept by place, with no lots or expiry. Accepted, 2026-12-08, the owner's answer: "Lots and expiry". The release order is TinapayanBMS's (SOP-PRD-001's
earliest expiry first), with TinapayanHub's preference for an item's default place.

## Context

Flour, butter, yeast and eggs expire. The business's procedure releases the earliest expiry first and never what's past its
date, and a recall needs to know which lot went where.

## Decision

- **`StockLot`** is an item's lot: its number, its expiry (required when the item tracks expiry), the day it was
  received, the supplier and the receipt line that made it. An item, lot number and expiry are unique together. An
  item's shelf life in days suggests a receipt line's expiry.
- **Stock is kept per lot** (ADR 0022).
- **A release proposes its lots** (`ReleaseRules.ProposeLots`): in the requisition's issue-from location first, the
  item's default sublocation before others, then other locations, flagged; only lots still in date on the day the
  material is needed; earliest expiry first, then earliest received, then the largest quantity. What can't be covered
  is left open on the requisition. The warehouse can change the proposal before posting. **A lot past its expiry is
  never released.**
- **A return goes back to the lot it was released from.**
- The stock views colour a lot within the near-expiry days (Settings → Stock and Purchasing, 30 to start with) orange, and one past
  its date red; the Expiring report lists them.

## Consequences

- Every receipt line names a lot; one without the supplier's lot number gets the receipt's number and line.

## Rejected

- **Quantities per item only.** Simpler, but no earliest-expiry release, and no answer to a recall.

## Amendment (2026-12-09)

A lot doesn't keep the receipt line that made it: the receipt line names its lot (`ReceiptLine.LotId`), and the lot's
first receipt line is the one that made it. Each pointing at the other made a cycle of foreign keys, which the tests'
database reset (Respawn) can't empty without a superuser, and which nothing needed both ways.
