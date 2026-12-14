# 0011. Settings' About, the same in the four apps

Accepted 2026-12-14, the owner: "let's add About on the settings of all the four apps that displays information regarding the
app such as the database it is using, server address or host address, postgresql version, the runtime version it currently is
using, the version number of the app, etc."

## Why

Which version a PC has, which database it opened and where it reaches another app were in the log, the registry and each app's
Backups tab. They are the first things asked when one PC doesn't work and another does.

## Decision

- **One tab, About, last in each app's Settings**: `AboutApp` (Tinapayan.Shared.Components) over `AboutState`
  (Tinapayan.Shared.Presentation), a card for each `IAboutPart` the app registers, in that order. The app's own card
  (`AppAbout`) is shared; so is the database's (`DatabaseAbout` over `DatabaseInfo`) for the three that open it themselves.
- **What's known is shown at once, and what's asked for after it.** A part that can't be read says why on its own card, and the
  others stay: About is opened when something doesn't work.
- **TinapayanMMS asks its server** (`GET /api/v1/server/about`, for anyone signed in), as its app never reaches the database.
- **No password, key or account is told**, as **Copy** puts all of it in a message to whoever helps.
- **A setup's version is its app's too**: `Build-Setup.ps1` gives it to the app's publish. Until now an installed app knew itself
  only as 1.0 and its commit.

## Consequences

- The version leaves the Backups tab of TinapayanRMS, TinapayanBMS and TinapayanSMS, where it was before.
- Something new worth telling is a line in a part, or a part of the app's own: the screen doesn't change.
- A build run from source says 1.0, with no commit: only a setup's has a number of its own.
