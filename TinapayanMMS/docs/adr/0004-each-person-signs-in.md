# 0004. Each person signs in: accounts, sessions and rights

**Status:** Accepted, 2026-12-08, the owner, asked whether each person should have their own account: "Each person
signs in". The model is TinapayanHub's users and access rights. Departs from TinapayanRMS's ADR 0017 ("no business
accounts") and from TinapayanBMS's staff who sign by picking their name.

## Context

The flow has steps that belong to different people: production files a requisition, a supervisor approves it, the
warehouse releases it; a buyer raises a purchase order, a manager approves it. TinapayanBMS has its staff pick their
name and role on each step under one app password, so anyone at a PC can sign as anyone. TinapayanHub has real
accounts: users with passwords, rights per area, an administrator who manages them, and services that check the rights
again behind the screens.

## Decision

- **A `User` has a user name, a full name, a password hash and a default location**, and is active or not. Passwords
  are hashed with PBKDF2-SHA256 at 600,000 iterations with a salt each, and are at least 8 characters. The first time
  the server runs on an empty database, the first app to connect asks for an administrator; there's never a default
  account. At least one active administrator always remains.
- **Rights are per area, each View, Edit and Approve** (`UserAccessRight`). The areas are Items, Suppliers,
  PurchaseOrders, Receiving, Requisitions, Releases, Returns, StockControl, Reports and Settings; Users are the
  administrators' alone. Approve applies where a form has an approval step: purchase orders, requisitions, and stock
  control's adjustments, count sheets and wastage. Edit brings View with it.
- **Nobody approves what they raised** (ADR 0024).
- **The server checks the rights**, in the use cases, against the signed-in user (`ICurrentUser`). The screens grey out
  what the user can't do, which is a courtesy, not the check.
- **A sign-in starts a session**: an opaque random token, kept hashed in `user_sessions` with the PC's name, when it was
  last seen and when it ends. Every request carries it. An administrator sees the sessions in Settings → Server and can
  end one. An idle app locks itself and asks for the password again, as TinapayanRMS's does.
- **Forms record who did each step** by the user's id, with the name kept as it was.

## Consequences

- An approval means the approver signed in, and the server refused anyone without the right.
- Someone has to manage the accounts. `scripts/Reset-Password.ps1` gives a forgotten administrator's password back to
  the PC that holds the server.
- MMS differs from its siblings; its manuals say so.

## Rejected

- **One password, names picked per step**, as TinapayanRMS, TinapayanBMS and TinapayanSMS have it. Anyone at a PC could
  approve as the supervisor.
- **Windows accounts (Kerberos or NTLM).** The business's PCs aren't in a domain, and several people share a PC's Windows
  account.
- **JSON Web Tokens.** Can't be ended before they expire without a list of ended ones, which is the session table again.
