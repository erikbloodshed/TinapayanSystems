# 0036. The components, the page scripts and the window are shared

**Status:** Accepted, 2026-12-13, the owner, with the plan to manage the business's four apps as one repository ("do the remaining
steps"). The repository's [ADR 0007](../../../docs/adr/0007-shared-components.md) decides it for the four; this one gives the two
projects their place in this app's layers.

## Context

The screens' fields, tables, trees, dialogs and Vim keys, `app.js`, `vim.js` and the window's code were copied into each of the
four apps, and fixed in one at a time.

## Decision

- `Components` may reference `Tinapayan.Shared.Components`, and `Maui` `Tinapayan.Shared.Windows` (`LayerTests.MayReference`).
- **The page scripts' tests are the shared `Tinapayan.Shared.PageScripts.Tests`**, run once for the four apps, not a project of this
  app's: the decision to test them in headless Edge stands.
- The gates that read the Components and Maui assemblies read the shared ones too.

## Consequences

- A change to a shared component is tested against four apps before a push.

## Rejected

- **Keeping this app's page scripts' tests beside the shared ones**: the same file tested twice.
