# 0022. The company's name, address and logo have a Settings page of their own

Accepted 2027-01-01, the owner: "If there is a settings for company name and address as well as the logo, separate this into its own
group so that user can change company name such as "Tinapayan Festival Bakeshoppe"".

## Why

The three were on Settings → Printing, under the paper and above the note at each page's foot, and only the printouts used them. The
name in the window's title was fixed in the code, so changing the company's name meant a new version of each app.

## Decision

- **Settings has a Company page**, the first of the Business group: Company Name, Address and Logo. Printing keeps the paper, the
  note, the type's size and what prints.
- **The name saved there is the company's name everywhere the app shows it**: the window's title and heading, and the printouts. It's
  "Tinapayan Festival Bakeshoppe" until one is saved, and the page shows that, where Save can keep it as it is: TinapayanRMS's
  printouts have no heading until something in it is saved. A company has to have a name, so an empty one is refused.
- **The name is remembered on each PC as well** (`MainWindowState`), as the title shows before anyone signs in.
- **They stay in the row printing's settings are in** (`print_settings`), so nothing in the database changes. Each page saves only its
  own: it reads the row again as it saves, and leaves the other page's as it is.
- **What the apps share of it is in `Shared/`**: `CompanyPage` over `CompanyFormState`. An app says where it's kept.
- **Each app keeps its own**, as its settings are its own.
- **TinapayanRMS and TinapayanMMS have it now.** TinapayanSMS and TinapayanBMS take it when their own work starts again; until then
  theirs is on Printing, and the name in their title is fixed.

## What keeps the first name

What setup writes as it installs an app: its publisher, and the shortcut's description. It's done before there's a database to read.

## Turned down

- **A sixth group of Settings**: the groups are the same in every app (0013), and one page is no group.
- **A table of its own**: a migration in each app, to hold what one row already does.
