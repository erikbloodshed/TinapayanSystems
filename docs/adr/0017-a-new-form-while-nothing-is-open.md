# 0017. A new form while nothing is open

Accepted 2026-12-26, the owner: "Replace empty items such purchase orders, item lists, etc. with actual new forms instead of a message
like "No <form> open". and the button should go away."

## Why

A record screen with nothing open had an empty card beside its list: "No purchase order open." and a New button. It was a page with
nothing to do on it but press the button. TinapayanMMS's numbered forms opened on it each time; its Items, and TinapayanRMS's three
views, opened on a blank form, and showed the card once their last tab had closed.

## Decision

- **A record view with nothing open shows a new record**, started as New starts one, in the preview tab: as the view opens, and once its
  last tab closes or its record is deleted. The card and its button are gone.
- **It's shared and each view asks for it** (`RecordViewState.StartBlank`). TinapayanRMS's and TinapayanMMS's do. TinapayanSMS's and
  TinapayanBMS's, on hold, don't yet, and keep the card: each takes `StartBlank`, `CanClose` on its strip, and the card's removal.
- **An untouched new form that's the only tab is the view with nothing open** (`IsBlank`), whoever started it. It has no ✕, as there's
  nothing in it to close. A record picked, or opened in a tab of its own, takes its place, even once a double-click kept it.
  It has no row in the list, which New's has.
- **In TinapayanMMS's one strip it stands for its screen**: its ✕ closes the screen, and it has none as the window's only tab. The
  form goes with it, for a fresh one the next time, as some of what's picked in one isn't a change to save (a stock transfer's From). This
  replaces, in its ADR 0056, a screen having a tab of its own while no record is open in it, and the last record closed leaving the
  screen's own tab: both are the new form's now.
- **Someone who may only look sees the new form too, read-only**, as Items always showed it: nothing in it can be typed or saved.
- **An untouched new form keeps up with the day** in TinapayanMMS, whose forms are dated: a load gives it today's date, and Material
  Transfers' the user's location as it now is, and a screen left open loads as the day changes (`DayReloads`). Left open overnight, it
  would otherwise be saved with yesterday's. What was typed and undone in it can't be redone after that: Redo would bring the old date back.

## Consequences

- An order is typed straight away on opening Purchase Orders, with no click before it.
- This replaces "No order open." among the wordings of [0015](0015-the-screens-dont-explain-themselves.md), in the two apps.
