# 0025. Stock is counted, not valued

**Status:** Accepted, 2026-12-08, the owner's answer: "Quantities only". Amended by ADR 0061, 2026-12-28: what a
material transfer takes out has a cost; what's in stock still has none.

## Context

TinapayanRMS keeps the raw materials' costs and works out every product's cost from them. TinapayanHub values stock by
moving average cost, written beside every posting. A second valuation of the same materials in MMS would disagree with
TinapayanRMS's.

## Decision

- **Stock is counted in quantities only.** No cost on a level, a movement or a lot.
- **Purchase orders carry prices**, since they're what's purchased: an estimate, an approved total, a confirmed price,
  with each line's discount and the VAT (ADR 0027). A receipt line keeps its price for reference. Neither values the
  stock.
- **No report shows stock's value.**

## Consequences

- TinapayanRMS stays the one place costs are worked out.

## Rejected

- **Moving average cost**, as TinapayanHub has it, and **FIFO by lot.** A valuation MMS would keep beside TinapayanRMS's.
