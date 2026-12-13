# 0016. The page scripts are tested in headless Edge

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0020.
Amended 2026-12-13 by [ADR 0036](0036-the-components-are-shared.md): the scripts and their tests are the repository's shared ones.

## Context

`app.js` and `vim.js` do what the browser does before Blazor hears of it: the title bar, the number boxes, the Vim keys.
bUnit doesn't run JavaScript.

## Decision

- **`tests/TinapayanMMS.PageScripts.Tests`** runs the app's own `app.js` and `vim.js`, linked from Components'
  `wwwroot`, in **headless Edge through Microsoft.Playwright**, over a few lines of markup shaped as the components draw
  it. Playwright drives the Edge installed on the PC (`Channel = "msedge"`), which GitHub's Windows runner has too.
- **What the scripts call back into C# is a stand-in in the page** that records each call.
- **Keys and text come from Playwright's keyboard and mouse**, as a person's do.

## Consequences

- A change to `app.js` or `vim.js` gets a test there.

## Rejected

- **Checking the scripts by hand in the window only.** Every change would be checked again by hand, or not at all.
