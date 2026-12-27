# Tests

Loaded when working under `tests/`. The root `CLAUDE.md` has the commands that run them; ADR 0014 says what's tested
where.

Tests (TUnit, AwesomeAssertions) use a real database, and nothing is mocked but what only a window has.

- **One test project per layer**:
  - `ApplicationCore.Tests`: the rules and validators, with no database.
  - `Infrastructure.Tests`: repositories, `StockPoster`, numbering and the queries, on PostgreSQL, with concurrency
    tests that run two saves side by side, each with its own connection.
  - `UseCases.Tests`: every editor and query on real repositories, signed in as a test user (`TestUsers`) and with a
    recording change feed (`RecordedChanges`), so a test checks the rights and the change a use case publishes.
    `EverySaveAnnouncesTests` fails until a new save is in it.
  - `Server.Tests`: MMS Server in memory (`Microsoft.AspNetCore.TestHost`) over its own database, every use case
    called through `TinapayanMMS.Client` as the app calls it: each method's round trip, sign-in and sessions, and the
    status codes (401, 403, 409, 422).
  - `Presentation.Tests`: the screen states, over the use cases in process. A record screen's draft is tested with no
    database, by CsCheck's random sequences, each step only what the screen lets the user do, with undos, redos, saves
    and loads among the edits.
  - `Components.Tests`: the DI wiring, the page's list of Syncfusion scripts and its Syncfusion theme, the Vim keys' C#,
    the components rendered with bUnit, and the architecture's rules in `Architecture/`, with no database and no MAUI.
  - `Tinapayan.Shared.PageScripts.Tests`, in `../../Shared/tests`: the page's own scripts, `app.js`, `vim.js` and `syncfusion-grid.js`, in headless Edge through Playwright (ADR 0016).
  - `Tests.Common` is a plain library of shared fixtures, not a test project.
- **Each database-backed project runs against its own database**, `tinapayanmms_test_<project>`, never the dev
  `tinapayanmms` database; Respawn resets it before each test.
- **Database test classes inherit `PersistenceTestBase` from `Tests.Common`, and each concrete class must also carry
  `[NotInParallel(DatabaseCollection.Name)]` and
  `[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]`.** Without the first,
  its tests run side by side against one database; without the second, TUnit can't construct it. `DatabaseFixture` and
  `DatabaseCollection` are defined in each project's own `Fixtures/`.
- **TUnit runs every test in parallel, a class's own tests included**, unless a `[NotInParallel]` key holds them apart.
  Each test gets a new instance of its class: set a thread's state in the test, not the constructor.
- **A test that drives a screen's state runs in `UiThread.RunAsync`** and waits for the screen's work with
  `Settle.UntilAsync`, never a fixed delay.
- **Decimal test data** goes in a `[MethodDataSource]` method as `m` literals: an attribute can't hold a `decimal`.
- **Test names are sentences**: `Two_returns_of_one_line_at_once_never_take_more_than_came`, `A_transfer_line_can_t_drop_under_what_came_back_of_it`.
- **A component test** builds its context with `AppServices.NewContext()`, and awaits bUnit's waits
  (`WaitForAssertionAsync`, never the blocking `WaitForAssertion`).
