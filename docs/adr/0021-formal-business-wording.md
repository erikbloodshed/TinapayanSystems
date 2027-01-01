# 0021. Formal business wording

Accepted 2027-01-01, the owner: "Stop using "shop" since it is not a business word. Shop indicates something that is not formal.
Review the wording of the whole codebase look for word or paragraph that does not connotes to business or not formally used in the
business and accounting world."

## Why

The apps called the company "the shop", and some labels and messages were worded as people talk: "Something went wrong", "Bought
In", "Price Then". Printouts go to suppliers, customers and the accountant, and the screens are a business application's.

## Decision

- **The company is "the business"**, never "the shop", on screens and printouts, in the manuals, the comments, the code's names and
  the database's columns. Its own name, Tinapayan Festival Bakeshoppe, stays as it is.
- **These terms are used**, one for one thing in every app:

| Instead of | Write |
|---|---|
| shop-wide, shop default; made in the shop | business-wide, business default; made in-house |
| PC, app (on a screen or in a user manual) | computer, application |
| with VAT; VAT out | VAT-inclusive; VAT-exclusive, net of VAT |
| what it charges; last price paid; dearest brand | selling price; last purchase price; highest-priced brand |
| Buy, Buy In, Buy Cost, Bought In | Purchase, Purchase Unit, Purchase Cost, Purchased In |
| Price Then, Price Now; Cost Now, Cost Today | Previous Price, Current Price; Current Cost |
| Put Back; put right; Left Over | Return to Stock; corrected; Excess |
| Typed in by, Put in by | Encoded By; Added By where a rule did it |
| Most a Day; Short By; Short % | Daily Maximum; Shortfall; Shortage % |
| Work Out, Worked Out | Calculate, Calculated |
| To Come; Still to Make | Outstanding; Remaining |
| Extra Info; Start Over | Additional Information; Reset Database |
| tick, untick; pick | select, clear; select |
| throw away; is not there any more | discard; no longer exists |
| Something went wrong; whoever set up the app | An error occurred; your system administrator |
| can't, isn't, it's | cannot, is not, it is |

- **The trade's own terms stay**: Wastage, Markup, Stock on Hand, Stores, Posted, Pre-weigh.
- **A comment or a developer document may contract** ("can't"); it's read by developers only. It doesn't say "shop" either.
- **Labels are as short as [0015](0015-the-screens-dont-explain-themselves.md) has them**: 1 to 3 words.
- **`WordingTests`** (`Shared/testing/Components`) is in each app's component tests, and fails on "shop", a contraction or a replaced
  label in what the user reads: the sources under `src/` and `installer/`, without their comments, and the user manual. Words that are
  also ordinary ones, such as "tick", "pick", "PC" and "app", it leaves to the review.

## What keeps the old word

- What the owner said, quoted in a decision record.
- Migrations already applied, by name and content: a database records them by name.
- The comment that ends setup's lines in PostgreSQL's access file, which no screen shows. Another app's setup of an earlier version
  finds the lines by it, and wouldn't see that the other computers are still let in.
- A renamed report column's `Key`, which no screen shows: the order, filters and hidden columns a user saved are kept by it.

## Consequences

- The earlier decision records were reworded for this, and only for this: what they decided is as it was.
- Someone used to the earlier labels finds the new ones in the user manuals.
