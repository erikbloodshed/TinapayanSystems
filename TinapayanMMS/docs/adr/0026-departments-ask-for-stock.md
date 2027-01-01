# 0026. Departments ask for stock, not job orders

**Status:** Accepted, 2026-12-09, the owner: "Job order is nothing to do or does not concerned with how the materials are
being transferred or requested to the production. basically, departments, one which is the production, requested for the
stock transfer. there are other departments requesting stocks such as store, kitchen, packaging, utilities, etc."
Replaces the job-order part of ADR 0019.

## Context

ADR 0019 had a requisition carry TinapayanBMS's job order reference as typed text (`PS-2026-0012`), its releases, the
returns from them and their movements keep it, and the Consumption per Job Order report group by it. That took every
requisition to be production's, for a job order. It isn't: the warehouse issues to several departments, production
among them, and the store, the kitchen, packaging and utilities ask too. A job order says nothing about who took the
materials, and the other departments have none to give.

## Decision

- **A list of departments in Settings → Departments**: a name (unique ignoring case) and whether it's in use. Kept
  with Settings' Edit right, read by anyone signed in, as the units, categories and locations are. None is seeded: the
  business adds its own.
- **A requisition names the department asking** (`department_id`, required), picked from those in use. One taken out
  of use stays on the requisitions that name it and can still be saved on them.
- **Its releases, the returns from them and their movements keep the department.** A return picks the department the
  materials went to, then that department's release lines; nothing comes back beyond what was released to it, less
  what came back before.
- **The Consumption per Department report** (in place of Consumption per Job Order) groups releases less returns by
  department and item. The stock card, Find and the printouts show the department where they showed the job order.
- **A department a form names can't be deleted**: it's taken out of use instead, as a location is (ADR 0022).
- **No job order anywhere in MMS.** TinapayanBMS keeps its job orders (ADR 0019); MMS doesn't ask for them.

## Consequences

- The warehouse sees who took what, for every department, and production's figures stand beside the others'.
- A department's name is typed once, so the report doesn't split "Kitchen" and "kitchen".
- The migration drops the job order columns. Nothing was released against a job order before it, so no history is
  lost; a database that had requisitions would need them given a department first.
- Production's use can't be broken down by job order in MMS. TinapayanBMS, which plans the job orders, keeps that.

## Rejected

- **Keep the job order and add a department.** Two things to type on every requisition, one of them meaningless for
  all but production.
- **The department as typed text**, as the job order was. Names would drift ("Kitchen", "kitchen", "Kitchn") and split
  the report.
- **A department on each user**, the requisition taking the raiser's. A storekeeper raises requisitions for several
  departments; who asked isn't who typed it.
