# 0023. Darker text: the theme's own grays, and white on a button in the accent

Accepted 2027-01-02, the owner: "The ui's text seems straining to the eyes. Scour the web and suggest light ui themes that have a much
darker text than the one we currently use." Of the five shown beside the current one, they took the one recommended, Tailwind's, and:
"don't leave buttons and printouts". The same day: "darken the amber warnings too". Replaces
[ADR 0019](0019-white-cards-on-a-light-grey-page.md)'s "the text stays Catppuccin Latte's".

## Why

Latte's text is a soft grey-purple, from a palette made to sit between low and high contrast. By WCAG's formula, on the tables' grey
(`#eff1f5`), which asks for 4.5:1 at the least and 7:1 at its strict level:

| | Before | Now |
|---|---|---|
| Text | `#4c4f69`, 7.1:1 | `#111827`, 15.7:1 |
| Labels, notes, read-only fields | `#5c5f77`, 5.5:1 | `#374151`, 9.1:1 |
| A box's placeholder, an icon | `#7c7f93`, 3.5:1 | `#6b7280`, 4.3:1 |

Labels are 12 to 13px, where low contrast is felt most. A main button's text was Latte's light grey `#dce0e8`: 2.4:1 on
TinapayanRMS's Sapphire, 2.9:1 on TinapayanSMS's Teal, 3.7:1 on TinapayanBMS's Blue and 4.1:1 on TinapayanMMS's Mauve.

## Decision

- **The text is the theme's own**, Tailwind's grays: `base.css` no longer sets Syncfusion's text variables but the disabled ones, and `--heading-foreground` and
  `--muted-foreground` are drawn from them.
- **A value that can't be changed is still read**: in a disabled picker, date box or tick box's label it's gray-600 (`#4b5563`, 6.7:1),
  where the theme's gray-400 is 2.2:1, as Latte's was 2.3:1. An entry of a menu or a list that can't be picked is gray-500.
- **A button in the accent has white text**, the theme's own too.
- **The accent reads at 4.5:1 or better** under white. Sapphire and Teal didn't, so TinapayanRMS's accent is Sapphire with a
  quarter of black (`#187788`, 5.2:1) and TinapayanSMS's Teal with a fifth (`#12757b`, 5.5:1). Blue (4.9:1) and Mauve (5.4:1)
  stay. The accents' tints stay, as the text on them is dark.
- **A printout has the same grays**, written out in each app's `print.css` and `PrintDocument`, as a printed page has no theme.
- **A warning's text or icon is the deep amber** the notices had already (`--warning-foreground`, `#915c13`: 5.6:1 on white, 5.0:1 on a
  table's grey), where it was Latte's Yellow (`#df8e1d`, 2.6:1) or, in TinapayanMMS, its Peach (`#fe640b`, 3.0:1). Yellow stays for a
  warning's border.
- **The surfaces, the borders, the tables' greys and the other status colours stay** as ADR 0019 has them.

## Turned down

- **Fluent 2's and Carbon's** neutral grays: as dark, but with none of the blue the surfaces have.
- **Primer's**: its labels (`#59636e`, 5.4:1) are no darker than Latte's were.
- **Modus Operandi's** pure black (18.6:1): the darkest, but its labels are lighter than Tailwind's.
- **White on Sapphire as it was**: 3.1:1, still too faint.

## Consequences

- An upgrade of Syncfusion that changes the theme's grays changes the apps' text with it.
