# 0015. The screens don't explain themselves

Accepted 2026-12-24, the owner: "There are too many redundant captions that are too obvious to the users right now that clutters
the user interface. [...] It makes the user seems dumb. This is the reason we have a user manual. Start with TinapayanRMS and
TinapayanMMS."

## Why

A caption had been added wherever something could be explained: what a report's columns mean, what a password box is for, what
to do with an empty table. Each was true, and together they stood between the user and the work, on screens used every day by
people who know them. The user manual says all of it already.

## Decision

- **A screen shows no text that explains it.** The labels, the buttons and the headings say what it does; the user manual says
  how it works. That's so for a caption under a heading, a page of Settings' sentence, a "More about this", what to do with an
  empty table, and how to use a tab with no record open.
- **Three kinds of caption stay**, each as short as it can be:
  - **a figure or a state** the screen shows nowhere else: "Pack cost 42.58 ÷ 6 products = 7.10 per unit", "No daily backup";
  - **why something is closed or refused**: the right it needs, a cancelled order;
  - **what can't be undone or seen again**, where it's done: Master Reset, a key shown once, a certificate to trust.
- **What's worth a word at one box or button is its tooltip**, a sentence, two at most: the least a password takes, what Clone
  copies.
- **What a caption said goes in the user manual** in the same change, where it isn't there yet.
- **This replaces two lines of [0013](0013-settings-in-groups.md)**: a page of Settings is headed by its name and who it's for, with
  no sentence, and has no `MoreAbout`. The sentence stays in its `SettingsPage`, as the search still finds a page by it.

## Consequences

- TinapayanRMS and TinapayanMMS are done. TinapayanSMS's Settings has lost its pages' sentences with them, as its dialog is the
  shared one; its own captions and its `MoreAbout`s are next, and `MoreAbout` goes with the last of them. TinapayanBMS waits for
  its owner.
