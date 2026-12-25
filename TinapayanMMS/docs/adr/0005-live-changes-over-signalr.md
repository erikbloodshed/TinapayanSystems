# 0005. Live changes over SignalR

**Status:** Accepted, 2026-12-08, the owner, asked whether the other PCs should see changes as they happen: "Yes, live".
Amended 2026-12-23: a dropped connection is tried again for as long as it takes. Amended 2026-12-25: a screen loads once for all
that one save changed.

## Context

The siblings' PCs see another PC's change when they refresh. In MMS the flow is passed from one person to the next: a
requisition waits for a supervisor, an approval waits for the warehouse, a purchase order for a manager. Without a
signal, each waits for someone to press Refresh.

## Decision

- **The server tells every connected app when a record changes.** After a use case commits, it calls
  `IChangeFeed.Published(area, id)`; on the server, that's `ChangesHub` at `/hubs/changes`, an ASP.NET Core SignalR hub
  that only a signed-in session can join. It sends what changed, never the record: the app reads it through the use
  cases, with the reader's rights.
- **The app's `ChangeFeedClient`** (`TinapayanMMS.Client`, `Microsoft.AspNetCore.SignalR.Client`) raises the change to
  the screen states, which reload what they show through `LoadLatest`: a list, the approvals waiting in the title bar,
  a stock view.
- **A screen loads once for all that one save changed.** A save tells of each thing it changed, a transfer of 20 items 22 times,
  and a screen that showed them loaded 22 times, its loads side by side, on every PC. It waits 200 ms from the first change it
  shows, then loads once; a change that comes while it loads loads it once more after it, so none is missed. It
  waits 5 seconds at most for one that hangs, as one asked as the line was lost does.
- **An open form follows another PC's save only while nothing is typed in it**; otherwise its Save is refused, as ADR
  0012 has it. A change never overwrites what's being typed.
- **A dropped connection reconnects by itself**, and the screen reloads once it's back, so nothing missed while it was
  away stays missed. It's tried at once, after two seconds, then every 10 seconds until it's back or the session ends:
  SignalR's own tries end after 42 seconds, and left every PC on its own once the office PC had started again.

## Consequences

- A supervisor sees a new requisition at once, and the warehouse an approval.
- Tests use a recording `IChangeFeed`, so a use case's test checks what it published. `EverySaveAnnouncesTests` holds every
  save to it (added 2026-12-25): what the database holds is compared before and after each, and what changed has to have been told.
- One more connection per app, over the same pinned HTTPS (ADR 0003).

## Rejected

- **On refresh only**, as the siblings have it.
- **Polling.** Every app asking every few seconds is load for nothing most of the time, and still late.
- **Sending the changed record itself.** It would bypass the reader's rights, and a record the reader can't see would
  reach them.
