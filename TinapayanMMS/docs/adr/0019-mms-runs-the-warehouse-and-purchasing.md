# 0019. MMS runs the warehouse and its purchasing; TinapayanBMS keeps planning and pre-weigh

**Status:** Accepted, 2026-12-08, the owner's answers: "MMS runs the warehouse", "Purchase orders in MMS", and "Remove
Job Orders from the feature. BMS handles that one." The job order on a requisition was replaced on 2026-12-09 by the
department asking (ADR 0026). The hand-over was made on 2026-12-13 (ADR 0038).

## Context

TinapayanBMS already keeps raw-material stock under the business's procedure SOP-PRD-001 (since 2026-11-29): two stores,
primary storage (the warehouse) and the pre-weigh department; receiving (`RR`), purchases (`PO`), the Material
Requirement (`MRQ`), the requisition and transfer (`MRS`) and adjustment requests (`SAR`). On 2026-12-08 its stock
cards held no movement. The business has moved features between its apps before: TinapayanRMS's Production Plan went to
TinapayanBMS, its batching too, and sales orders to TinapayanSMS. The procedure's Purchasing and Warehouse Officer does
both the purchasing and the warehouse.

## Decision

- **MMS is the warehouse's app**: its items, suppliers, purchase orders, receiving, requisitions from the departments,
  approvals, releases, returns, wastage, adjustments, counts and transfers, at any number of locations.
- **TinapayanBMS keeps planning and production**: orders, the Production Schedule, its job orders and Batch Sheets, the
  Material Requirement, and the pre-weigh store with what the kits use.
- **Job orders are TinapayanBMS's.** MMS keeps no list of them, and asks for none: a requisition names the department
  asking, and the Consumption per Department report groups by it (ADR 0026, which replaced the job order reference
  this record first put on a requisition).
- **The hand-over is a separate change in TinapayanBMS**, made once MMS is in use: its receiving, purchases and the
  warehouse's side of its requisitions retire; it files its requisitions in MMS and reads the warehouse's balances
  through MMS Server. Until then, the user manual says to receive in one app only.

## Consequences

- One record of the warehouse's stock, with nothing to move from TinapayanBMS.
- MMS's requisitions are typed for each department until TinapayanBMS files production's.

## Rejected

- **MMS independent of TinapayanBMS.** Two stock records for the same materials.
- **MMS taking all stock, pre-weigh's too.** Pre-weigh's stock is used up by the kits TinapayanBMS weighs; splitting the
  kits from their stock would make every weighing a call between the apps.
- **A job-order list of MMS's own.** TinapayanBMS has them already; a second list would drift from it.
