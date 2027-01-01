# 0003. HTTPS with the server's own certificate, pinned by each PC

**Status:** Accepted, 2026-12-08, the owner, asked how passwords and data should cross the business's network: "HTTPS,
pinned certificate". Departs from TinapayanRMS's ADR 0019, which keeps its read-only Recipe API on plain HTTP.

## Context

TinapayanRMS's Recipe API is read-only, behind a key, on a network the owner trusts, so its ADR 0019 left it on plain
HTTP. MMS Server's traffic is different: every sign-in carries a person's password (ADR 0004), every request a session
token, and requests change stock. On plain HTTP anyone on the network could read them. The business has no domain, no
certificate authority and no public name for the server, so a certificate from a public authority isn't to be had.

## Decision

- **The server makes its own certificate** at setup (`scripts/Setup-Server.ps1`): self-signed, RSA 3072, for the PC's
  name and addresses, kept in `%ProgramData%\TinapayanMMS\Server` readable only by the service and Administrators.
  Kestrel serves HTTPS with it on port 5292. There's no plain HTTP listener.
- **Each PC pins the certificate's SHA-256 fingerprint.** `Setup-Server.ps1` prints it, and the MSI's Server page takes
  the server's address and fingerprint into `installation.ini`. A PC installed without them asks at its first
  connection, showing the fingerprint for an administrator to compare with the server's, and keeps it.
- **`Client` refuses any other certificate**, on its HTTP calls and on SignalR's WebSocket alike (ADR 0005): it checks
  the fingerprint, not a chain of trust. A server whose certificate is replaced is pinned again the same way.

## Consequences

- Passwords, tokens and stock data are encrypted on the network, and a PC talks only to the server it was set up for.
- A replaced certificate stops every PC until it's pinned again, which is the point.
- One more step at setup. The fingerprint is shown in Settings → Server, so an administrator can always check it.

## Amended 2026-12-10: setup checks the server and offers to pin it

With setup (ADR 0029), a workstation's install finds MMS Server on the business's network (ADR 0030) or takes its typed
address, and checks it there and then: it reads the certificate's fingerprint off the server's HTTPS answer and shows it,
with **Trust this certificate** ticked, to compare with the server's PC's. Kept ticked, the fingerprint goes into
`installation.ini` as the MSI's Server page put it, and the app connects without asking; unticked, the app asks at its
first connection, as before. The fingerprint is still what's trusted, never the answer to setup's question on the
network: setup only saves typing it, and an administrator still compares it. The server's PC's setup shows its own
address and fingerprint at the end, to give the other PCs.

## Rejected

- **Plain HTTP on a trusted network** (TinapayanRMS's ADR 0019). Passwords would cross the network as text.
- **A certificate from a public authority.** It needs a public domain name, which the server doesn't have.
- **Trusting the self-signed certificate in Windows' store on every PC.** Every PC's store changed by hand, and every
  certificate it trusts then trusted for MMS too.
