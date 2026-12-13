# 0006. What the apps' screens are built on, shared

Accepted 2026-12-13.

## Why

Step 8 of the plan ADR 0001 began. The state classes the screens are built on (`ScreenState`, `ScreenCommand`, the undo
history, the record tabs, the folder trees), the rules they word failures by and the window's lock were copied into each app:
about 45 files, of which most were the same line for line. TinapayanRMS's had guards the others' lacked.

## Decision

- **`Tinapayan.Shared.Presentation`** holds them, from TinapayanRMS's copy with what the others added, in `Screens/`, `Trees/`
  and `App/` (`AppLock`). It references `Tinapayan.Shared.Core` and no UI framework, so it's tested without a window.
- **`Failure`, `SavedSinceException` and `PasswordRules` go to `Tinapayan.Shared.Core`.** An app's own exception for a program it
  couldn't reach derives from `UnavailableException`, which `Failure` words: it names no app's. Each call
  that checks or makes a password says how long it must be, as TinapayanMMS's are longer.
- **How a record says it has been saved since is the app's.** TinapayanRMS and TinapayanMMS compare when it was last saved,
  TinapayanBMS and TinapayanSMS its row's `xmin`. The shared `RecordScreenState<TSnapshot, TVersion, TCheck>`,
  `RecordViewState<TForm, TCheck>` and `IRecordListHost<TCheck>` take the two as types, and each app closes them in a thin class
  of the same short name, so its screens read as before.
- **`AppIcon` is one list with every app's icons**, as the trees and menus that name one are shared. Each app still says which
  of Syncfusion's icons draws each.
- **`AppScreen`, the links between screens, sign-in and what one app alone has stay in the app**, as do `PrintRules`, which word
  each app's own paper sizes.
- **The apps' architecture tests check the shared assembly as well as the app's own.** They found the app's through a type that
  has moved, so left alone they'd have checked only the shared one and passed.

## Turned down

- **One way of saying a record was saved since, for all four**: it would change two apps' database models for no gain to the user.
- **An `AppIcon` for each app behind an interface**: more code than the list.

## Consequences

- A fix to undo, a tree or a screen's loading is made once, and every app gets a new version.
- A member the apps' screens call on a shared class is public, where it was internal to the app.
