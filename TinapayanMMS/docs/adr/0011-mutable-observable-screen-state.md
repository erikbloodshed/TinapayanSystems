# 0011. Mutable, observable screen state; figures hear of a change from whoever made it

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADRs 0003 and 0012 together.

## Context

TinapayanRMS tried an MVVM library (ReactiveUI) and left it for state classes of its own, which its shared components
(`LineGrid`, `FolderTree`, `ScreenBase`) are built over. MMS copies those components, so it takes the state they expect.

## Decision

- **The screens' state is mutable and observable**: `ObservableState`, a plain `INotifyPropertyChanged`, with
  `ScreenCommand`, `Interaction`, `Derived<T>` and `UndoHistory<TSnapshot>`, the app's own, and no MVVM or state
  library. Snapshots for undo and the dirty check are immutable records.
- **A value worked out from others is a plain getter**, and a figure worked out from a table or many fields (a line's
  standard quantity, a form's totals) a getter over a `Derived<T>`, marked stale by whoever changed what it reads, never
  pushed.
- **What follows a change is called by the setter that made it**, in the order it has to run, never a subscription to
  the state's own properties.
- **Rx and DynamicData stay for what they do**: a load a newer pick cancels (`LoadLatest`), what one screen asks of
  another and the live changes (ADR 0005), and sorted, refreshed lists.

## Consequences

- TinapayanRMS's shared components and their tests come over as they are.
- Each draft's random sequences of steps check every figure against a fresh working-out (ADR 0014).

## Rejected

- **An MVVM or state library** (ReactiveUI, CommunityToolkit, Fluxor): each was weighed and turned down by
  TinapayanRMS, and its components bind to row objects by reference.
