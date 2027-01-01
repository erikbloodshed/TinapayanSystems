# 0030. MMS Server answers who's there on the business's network

**Status:** Accepted, 2026-12-10, the owner, among the setup's extras (ADR 0029): "Find the server automatically", so
nobody types `https://office-pc:5292` on each workstation.

## Context

Every workstation's app talks to one MMS Server, at the address its install was given (ADR 0002), and trusts it by its
certificate's fingerprint (ADR 0003). Typing the server PC's name right on each PC is the step people get wrong. The
business has no DNS of its own, no domain and nobody to look the address up; Windows names the PCs on the local network.

## Decision

- **MMS Server answers a broadcast on UDP port 5292** (`Discovery/DiscoveryResponder`), the same number as its HTTPS
  port, which is TCP. A request is 256 bytes starting `TinapayanMMS?1`; the answer is `TinapayanMMS!1`, the PC's name
  and the HTTPS port, smaller than the request, so the server can't be used to multiply traffic. Anything else is
  ignored. Only the Windows service answers (`Server:Discovery:Enabled` turns it on elsewhere); a port another program
  holds is logged and left.
- **The setup asks** (`ServerFinder`, ADR 0029): it broadcasts from each network card that's up, and from the PC itself,
  collects the answers for a second and a half, then checks each server over HTTPS at `/status`, by its name or, if the
  name doesn't resolve, the address it answered from, reading its version and certificate fingerprint.
- **A broadcast is never trusted**: it only names a PC to try. The fingerprint is what's trusted, as ADR 0003 has it:
  the setup shows it for comparing with Settings → Server, and pins it only when ticked.
- **Windows Firewall lets UDP 5292 in from the local subnet, on private networks**, beside the TCP rule: the MSI's
  Server feature and `Setup-Server.ps1` both make it.

## Consequences

- A workstation's setup lists the business's server by its PC's name; typing the address stays for a server on another
  subnet, or one whose PC is off.
- MMS Server listens on one more port, for one fixed question. The server's PC on a Public network answers nothing, as
  its HTTPS port is closed there too: the setup says so on the server's PC.

## Rejected

- **mDNS and DNS-SD** (Windows' `DnsServiceRegister`): a service record per server, but P/Invoke on both sides and
  behaviour that differs between Windows versions, for what one fixed question does.
- **Trying port 5292 on every address of the subnet**: slow, and it looks like a scan to whatever watches the network.
- **Answering with the certificate's fingerprint**: anyone can answer a broadcast; the fingerprint is read from the
  server's own HTTPS connection instead.
