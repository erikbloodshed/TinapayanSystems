# 0054. A new record is saved once, however often it's sent

**Status:** Accepted, 2026-12-25, the owner: "yes", to building it.

## Context

The network can fail after MMS Server has saved and before the app hears of it. The app says it can't reach MMS Server and to try
again, and the user does. A record saved before is guarded by the version it was opened at (`SavedVersionRules`), and an item, a
supplier or a user by its name. A new purchase order, material transfer, return, adjustment, stock transfer or count sheet had
nothing: it was made a second time, and a transfer took its stock out twice. So did Reorder Stock's orders and an imported file
of opening stock.

## Decision

- **The app gives each new form a key** (`SaveKeyToSend`, a random `Guid`), the same for as long as the form holds it, and sends it
  with every try. Reorder Stock and the opening stock import each have one until it's answered, whichever rows are read or file is picked
  meanwhile: the first try may still be running.
- **MMS Server keeps the key in the save's own transaction** (`SaveOnce`, table `save_keys`), with what the save told: one stands
  exactly when the other does. Writes take turns, so a try sent while the first still runs waits for it.
- **The same thing sent again is told the first answer**, and nothing is done.
- **Something else sent with the key is refused**: the form was changed since, or saved and then transferred. "Already saved,
  without your last changes. Open it from the list." The lists are read again, and the form keeps what was typed.
- **A record deleted since is saved anew. One that has moved on is refused**: a transfer reopened since isn't told as transferred.
  Reorder Stock's orders cancelled or deleted since are refused too, and its rows read again.
- **A repeat is told before anything is checked** against the records, which may have changed since: an item renamed doesn't
  make a posted import look refused.
- **A key is kept 30 days**, cleared as others are kept.
- A save with no key works as before.

## Consequences

- After a lost answer, trying again is always safe: what the message asks for is right.
- A form changed after a lost answer has to be put right on the saved record.
- **A new use case that makes a record with no unique name takes a key** and runs in `SaveOnce`.
- The key says nothing of two people typing the same slip, nor of one typed twice on purpose: those are two records.
- The app and MMS Server must be the same version (ADR 0002).

## Rejected

- **Asking the server, after a failure, whether it was saved.** The network that lost the answer loses the question too.
- **Recognizing a repeat by what's in it.** Two like transfers on a day are common.
- **The key as a column of each record.** Six tables, and neither Reorder Stock's several orders nor the import fits.
- **Changing the saved record to what was sent the second time.** Someone may have changed or transferred it meanwhile.
