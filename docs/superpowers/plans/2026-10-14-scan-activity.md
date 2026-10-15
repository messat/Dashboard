# Issue 4: Scan activity, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add the Scan activity page at `/scans`: every scan run, newest first, with repository, started, status and duration, filtered by repository and status through the URL, 50 a page, re-read every 10 seconds, with its loading, empty and error states, reading only.

**Architecture:** `IScanRunQueries` reads one filtered page of runs joined to their repositories, with the matching and total counts, plus the repository list for the select, each call in its own short-lived context. The page follows the Repositories page's pattern: a prerendered read persisted to the interactive render, one grid that changes from skeleton rows to rows, and a `PeriodicTimer` re-read on the injected `TimeProvider`. The page keeps its filters itself and writes them to the URL; it adopts the URL's filters when it opens and whenever navigation changes them. The Last scan badge and the same-name rule move out of Repositories into shared pieces both pages use.

**Tech Stack:** As Issue 3: .NET 10 Blazor Web App (Interactive Server), Fluent UI Blazor 5.0.0 and its Icons 5.0.0, EF Core reading SQL Server (SQLite in tests), NUnit, bUnit 2.11.3, `Microsoft.Extensions.TimeProvider.Testing`. No new package.

**Spec:** [docs/design/2026-10-14-scan-activity.md](../../design/2026-10-14-scan-activity.md). Read its Decisions and Testing before starting; this plan cites it as "the design, decision N". Issue 3's design (`docs/design/2026-10-14-scan-now.md`) and `src/Dashboard/Components/Pages/Repositories.razor` are the pattern this page follows. The visual spec is `docs/design/mockups/ScanActivity*.dc.html` and the `n-scans` note in `canvas.json`.

**Scope:** #131 (Task 1), #133 (Task 2), #134 (Tasks 3 to 5). After Task 5, one fresh review of the whole branch, then superpowers:finishing-a-development-branch.

## Global Constraints

- Branch: `feature/131-scan-activity`, from `origin/feature/86-scan-now` at `9e6c0ff`, with no upstream. Before the pull request, once Issue 3's pull request is completed, rebase onto `develop`.
- **Commits:** one per task, message starting `This commit` and ending with the task number. Never mention Claude, Opus or any AI tool; no `Co-Authored-By`. Add files by name. **Stop before pushing or opening the pull request.**
- **Board:** `az boards work-item update --org https://dev.azure.com/Blacklight-Internal --id <id> --state <Doing|Done>`. #131 to Doing at Task 1. #133 Doing at Task 2's start, Done at its commit. #134 Doing at Task 3's start, Done at Task 5's commit.
- **Code conventions:** as Issues 1 to 3 (RepoScanner ADR-021): sealed or static classes, explicit types, block bodies, `using (...) { }`, no implicit usings, a comment giving the reason for each non-obvious line, citing "Issue 4 design, decision N". Tests: NUnit, `Method_Condition_Result`, `Assert.EnterMultipleScope()`, bUnit through `FluentTestContext.Create()` and `UseInteractiveServer`, `FakeLogger<T>` for log lines, `FakeTimeProvider` for every timer.
- **Colour rule** (Issue 2): no hex colour in any component. Status badges use `--dash-status-*` from `tokens.css`, Running Fluent's brand tokens. The chips' dots use the same variables and tokens.
- **Fluent v5 names:** grid `FluentDataGrid` (`RowSize="DataGridRowSize.Medium"`), badge `FluentBadge`, spinner `FluentSpinner` (`SpinnerSize.Tiny`), tooltip `FluentTooltip` with `UseTooltipService="false"`, select `FluentSelect`, chips `FluentToggleButton` (`Pressed`), paging `FluentPaginator` with a `PaginationState`, bars `FluentMessageBar`, skeleton `FluentSkeleton`, nav icon `Icons.Regular.Size20.History` / `Icons.Filled.Size20.History`. Check each against v5.fluentui-blazor.net before use; most examples elsewhere are v4.
- **Timings:** re-read every 10 seconds through the injected `TimeProvider`.
- **Exact copy:**
  - Title `Scan activity`. Subtitle `Every scan run, newest first, so you can see the scanner is alive and which runs failed.` No `Click a row` text.
  - Columns `Repository`, `Started`, `Status`, `Duration`.
  - Select: label `Repository`, first option `All repositories`, then `{name} · {project line}`. Chips `Running`, `Completed`, `PartiallyCompleted`, `Failed`, in a group with `aria-label="Status"`.
  - Count `14 scan runs`, `1 scan run`, `0 scan runs`; filtered `3 of 14 scan runs` (the noun follows the total). While the first read runs, `Reading the scan database`; nothing when the first read failed.
  - Empty: heading `No scans yet`, text `The nightly job adds a row the first time it runs. Scan now on a repository adds one straight away.` Filtered empty: `No scan runs match these filters.` and a link `Clear filters` to `/scans`.
  - Read failed: `Can't read the scan database right now. The error is in the log. Trying again every 10 seconds.`
  - Repository cell: project line as Repositories (`Kudos Wall`, or `Kudos Wall · 36c582af` for a twin); name tooltip `Azure DevOps ID {guid}`. Started: `RelativeTime.Format`, tooltip `RelativeTime.Tooltip`.
  - Duration: `0:03`, `2:31`, `1:02:03`, hours unbounded (`26:03:04`), whole seconds rounded down, a negative gap `0:00`; no `CompletedUtc`: `-` hidden from screen readers, with visually hidden `Not finished`.
  - Logs: Error `Could not read the scan database for the Scan activity page`, with the exception. Information `The Scan activity page can read the scan database again`.
  - URL: `/scans?repo={Repositories.Id}&status={name}&status={name}`, statuses written in enum order.
- No em dash (U+2014) in any file. British English.
- At the end of each task, `dotnet build Dashboard.sln` has zero warnings and `dotnet test Dashboard.sln` passes with the 80% line coverage gate. 278 tests pass before Task 2. Filtered runs add `-p:CollectCoverage=false`.

## Review Focus

Inputs the design implies but its Testing table does not name, most likely to bite first. Each has its test in the task named.

1. **A hand-edited or stale URL** (Task 4): `?repo=abc&status=1&status=failed&status=Nope` must not throw (Blazor throws parsing a malformed `int?` query value, so `repo` is read as a string), and `1` must not become Completed (`Enum.TryParse` accepts numbers). Expected: no repository filter, Failed only: `ScanActivityTests.Open_WithAMalformedQuery_KeepsWhatItCanRead`.
2. **The nav item clicked while filtered** (Task 4): the same page instance gets new query parameters with no filter; it clears its filters and reads again: `ScanActivityTests.Navigate_ToTheBarePage_ClearsTheFiltersAndReads`.
3. **A filter changed while a read is still running** (Task 4): the older read's answer arrives last and must not replace the newer filter's rows: `ScanActivityTests.Filter_ChangedWhileAReadRuns_ShowsOnlyTheNewFiltersRows`.
4. **A link to a repository with no runs** (Task 4), such as one from Home for a repository only ever scanned locally: the select shows that repository and the page shows the filtered empty text, not the no-scans text: `ScanActivityTests.Open_WithARepositoryThatHasNoRuns_SaysNoneMatch`.
5. **A run over a day long, or a duration across a clock difference** (Task 4): hours are not wrapped at 24 and a negative gap is `0:00`: `ScanActivityTests.Duration_FormatsEachLength` cases `26:03:04` and `0:00`.

---

### Task 1: Design and plan (#131)

**Files:** `docs/design/2026-10-14-scan-activity.md` (written, approved 2026-10-14), `docs/superpowers/plans/2026-10-14-scan-activity.md` (this file).

- [ ] **Step 1:** Set #131 to Doing.
- [ ] **Step 2:** `python -c "import sys; print(sum(open(p, encoding='utf-8').read().count(chr(0x2014)) for p in sys.argv[1:]))" docs/design/2026-10-14-scan-activity.md docs/superpowers/plans/2026-10-14-scan-activity.md` prints `0`.
- [ ] **Step 3:** Commit both, `This commit adds the design and implementation plan for Scan activity: ...` ending `#131`.

---

### Task 2: `CompletedUtc` and the scan run query (#133)

**Files:**
- Create: `src/Dashboard/Data/ScanRunFilter.cs`, `ScanRunRow.cs`, `ScanRunPage.cs`, `RepositoryOption.cs`, `IScanRunQueries.cs`, `ScanRunQueries.cs`
- Modify: `src/Dashboard/Data/ScanRun.cs`, `src/Dashboard/Program.cs`
- Test: `tests/Dashboard.Tests/Data/ScanRunQueriesTests.cs` (new); `DashboardDbContextTests.cs`, `ProgramTests.cs` (modified)

**Interfaces:**
- Produces:
  - `ScanRun.CompletedUtc`: `public DateTime? CompletedUtc { get; set; }`, mapped by convention as an optional column. `ScanDatabaseSchema.ExpectedMigration` unchanged.
  - `public sealed record ScanRunFilter(int? RepositoryId, IReadOnlyList<ScanRunStatus> Statuses)` with `public static ScanRunFilter All { get; }` (null, empty). An empty `Statuses` means every status.
  - `public sealed record ScanRunRow(int Id, int RepositoryId, Guid AzureDevOpsId, string ProjectName, string RepositoryName, ScanRunStatus Status, DateTime StartedUtc, DateTime? CompletedUtc);`
  - `public sealed record ScanRunPage(IReadOnlyList<ScanRunRow> Rows, int MatchingCount, int TotalCount);`
  - `public sealed record RepositoryOption(int Id, Guid AzureDevOpsId, string ProjectName, string Name);`
  - `IScanRunQueries`: `Task<ScanRunPage> ListAsync(ScanRunFilter filter, int skip, int take, CancellationToken cancellationToken)`, newest `StartedUtc` first then highest `Id`; `Task<IReadOnlyList<RepositoryOption>> ListRepositoriesAsync(CancellationToken cancellationToken)`, sorted by name then project (`StringComparer.OrdinalIgnoreCase`) then `AzureDevOpsId`, in memory, as `RepositoryListQueries` sorts.
  - `ScanRunQueries(IDbContextFactory<DashboardDbContext>)`, singleton: one context per call, `AsNoTracking`. `ListAsync` joins `ScanRuns` to `Repositories` with a LINQ `join` (the model has no navigation), filters, orders, then `Skip`/`Take` in SQL, and counts with two `CountAsync`s. `skip < 0` or `take < 1` throws `ArgumentOutOfRangeException`.
  - `Program.CreateBuilder` registers `IScanRunQueries` as `ScanRunQueries`, singleton, beside `IRepositoryListQueries`.

- [ ] **Step 1:** Set #133 to Doing.
- [ ] **Step 2: Write the failing tests** (SQLite through `SqliteTestDatabase`, rows inserted with `Execute` as `RepositoryListQueriesTests` does, repositories from `SampleRepositories.Rows`):
  - `DashboardDbContextTests.ScanRuns_ReadCompletedUtc` (a value, and null) and `Model_MapsCompletedUtcAsOptional` (`IsNullable` true).
  - `ScanRunQueriesTests.ListAsync_ComesNewestFirst`; `..._OnATieInStartTime_PutsTheHigherIdFirst`; `..._GivesEachRowItsRepository` (name, project and Azure DevOps ID of id 6, `victim-repo`, `36c582af-93e3-1074-ddb1-59e2d924a496`); `..._ReadsCompletedUtc` (null for a Running run); `..._FiltersByRepository`; `..._FiltersByOneStatus`; `..._FiltersBySeveralStatuses` (Failed and Running out of all four); `..._WithNoStatuses_GivesEveryStatus`; `..._FiltersByRepositoryAndStatusTogether`; `..._SkipsAndTakes` (7 runs, `skip` 5 `take` 50 gives the 2 oldest); `..._CountsMatchingAndTotal` (filtered: 2 of 7; unfiltered: 7 of 7); `..._WithNoRuns_GivesAnEmptyPage` (0 and 0); `..._WithANegativeSkipOrNoTake_Throws` (`[TestCase(-1, 50)]`, `[TestCase(0, 0)]`).
  - `ScanRunQueriesTests.ListRepositoriesAsync_GivesEveryRepositoryInOrder` (the six sample rows, `DynamicsWorkbench` first, ids 6 then 1 last, including a repository with no runs).
  - `ProgramTests.CreateBuilder_RegistersScanRunQueriesOnce` (the same `ScanRunQueries` instance twice).
- [ ] **Step 3:** Run `dotnet test Dashboard.sln -p:CollectCoverage=false`: fails to compile.
- [ ] **Step 4: Implement** the Interfaces block. The status filter is `Statuses.Contains(run.Status)` on the converted column; the SQLite tests prove EF translates it. Comment `ScanRun.CompletedUtc` with RepoScanner's "Empty while the run is Running" and the design, decisions 7 and 8.
- [ ] **Step 5:** `dotnet build Dashboard.sln` then `dotnet test Dashboard.sln`: 0 warnings; all pass; coverage at least 80%.
- [ ] **Step 6:** Commit, `This commit adds ScanRuns' CompletedUtc to the dashboard's model and the scan run query: ...` ending `#133`. #133 to Done.

---

### Task 3: The shared status badge and repository label (#134)

A move with no visible change: Repositories' tests pass untouched, which is the proof.

**Files:**
- Create: `src/Dashboard/Components/Shared/ScanStatusBadge.razor`, `ScanStatusBadge.razor.css`, `RepositoryLabel.cs`
- Modify: `src/Dashboard/Components/Pages/Repositories.razor`, `Repositories.razor.css`
- Test: `tests/Dashboard.Tests/Components/ScanStatusBadgeTests.cs`, `RepositoryLabelTests.cs` (new). `RepositoriesTests.cs` unchanged.

**Interfaces:**
- Produces:
  - `ScanStatusBadge` component: `[Parameter, EditorRequired] public ScanRunStatus Status { get; set; }`. Renders `<span class="scan-status">` around a `FluentBadge` with class `status-running`, `status-completed`, `status-partially-completed` or `status-failed`, a `FluentSpinner` (`Tiny`, `AppearanceInverted`) inside only for Running, then the status name. The `.last-scan ::deep fluent-badge.status-*` rules and the badge spinner's 12 px size move from `Repositories.razor.css` to `ScanStatusBadge.razor.css` as `.scan-status ::deep ...`; the wrapper is `inline-flex`. Requested stays in Repositories.
  - `RepositoryLabel` (static): `IReadOnlySet<int> Twins(IEnumerable<(int Id, string Name, string ProjectName)> repositories)`, the ids sharing name and project with another, ignoring case; `string ProjectLine(string projectName, Guid azureDevOpsId, bool isTwin)`, `{project}` or `{project} · {first 8 of the ID}`.
  - `Repositories.razor` uses both: `<ScanStatusBadge Status="@scan.Status" />` in Last scan, and `Twins` worked out once per read rather than once per row.

- [ ] **Step 1:** Set #134 to Doing.
- [ ] **Step 2: Write the failing tests:**
  - `ScanStatusBadgeTests.Render_ShowsTheStatusAndItsClass`: `[TestCase]` per status: badge text equals the name, class as above.
  - `ScanStatusBadgeTests.Render_OnlyRunning_HasTheSpinner`.
  - `RepositoryLabelTests.Twins_OfTheSampleRows_AreTheTwoVictimRepos` (`{1, 6}`); `Twins_IgnoresCase` (`Victim-Repo` / `kudos wall` against `victim-repo` / `Kudos Wall`); `Twins_SameNameOtherProject_AreNot`; `ProjectLine_ForATwin_AddsTheIdsStart` (`Kudos Wall · 36c582af`); `ProjectLine_OtherwiseIsTheProject`.
- [ ] **Step 3:** Run: fails to compile.
- [ ] **Step 4: Implement** the Interfaces block, and switch `Repositories.razor` to it, removing its `StatusClass` and the twin search inside `ProjectLine`.
- [ ] **Step 5:** Build and test as before: all pass, `RepositoriesTests` unchanged.
- [ ] **Step 6:** Commit, `This commit moves the scan status badge and the same-name rule out of the Repositories page into ScanStatusBadge and RepositoryLabel, for Scan activity to share, with no change to the page: ...` ending `#134`.

---

### Task 4: The Scan activity page (#134)

**Files:**
- Create: `src/Dashboard/Components/Pages/ScanActivity.razor`, `ScanActivity.razor.css`, `src/Dashboard/Components/Shared/Duration.cs`
- Modify: `src/Dashboard/Components/Layout/AppNav.razor`, `README.md`
- Test: `tests/Dashboard.Tests/Components/ScanActivityTests.cs`, `DurationTests.cs`, `tests/Dashboard.Tests/Data/FakeScanRunQueries.cs` (helper), `SampleScanRuns.cs` (helper) (new); `AppNavTests.cs`, `ProgramTests.cs` (modified)

**Interfaces:**
- Consumes: Task 2's records and `IScanRunQueries`; Task 3's `ScanStatusBadge` and `RepositoryLabel`; Issue 3's `RelativeTime` and `PageHeader`.
- Produces:
  - `Duration` (static): `string Format(DateTime startedUtc, DateTime? completedUtc)`, the copy in Global Constraints; null for no `CompletedUtc`.
  - `ScanActivity.razor`, `@page "/scans"`, `[StreamRendering]`, `IDisposable`; injects `IScanRunQueries`, `TimeProvider`, `ILogger<ScanActivity>`, `PersistentComponentState`, `NavigationManager`. `[SupplyParameterFromQuery(Name = "repo")] public string? Repo` and `[SupplyParameterFromQuery(Name = "status")] public string[]? Status`. `internal const string PersistedStateKey = "Dashboard.ScanActivity.Page";` holding `public sealed record PersistedState(ScanRunPage? Page, IReadOnlyList<RepositoryOption>? Repositories, bool ReadFailed);`. `internal const int PageSize = 50;` `internal static readonly TimeSpan ReReadInterval = TimeSpan.FromSeconds(10);`
  - Test helper `FakeScanRunQueries`: `ListAsync` answers from a queue of `Func<Task<ScanRunPage>>` as `FakeRepositoryListQueries` does (the last repeating), keeping `ListCalls`, `LastFilter`, `LastSkip`, `LastTake` and `LastToken`; `ListRepositoriesAsync` answers `Repositories` (default: the six sample rows as options) or throws a settable `RepositoriesFailure`.
  - Test helper `SampleScanRuns`: `ScanRunRow Run(int id, int repositoryId, ScanRunStatus status, DateTime startedUtc, DateTime? completedUtc)` from `SampleRepositories`, and `ScanRunPage PageOf(int totalCount, params ScanRunRow[] rows)`.
  - `AppNav`: `FluentNavItem Href="/scans"` with the History icons, `Scan activity`, after Repositories.

How the page reads: each read, first or re-read, calls `ListRepositoriesAsync`, works out the filter from the page's state (a `repo` not in the list is dropped), then `ListAsync(filter, pageIndex * PageSize, PageSize)`. Each read takes a number; an answer from a read older than the newest started is dropped (Review Focus 3). A filter or page change reads at once and sets the paginator back to the first page on a filter change. The page holds its filters: `OnParametersSet` adopts the URL's filters only when they differ from the page's own (Review Focus 2), and a change made on the page writes `NavigationManager.GetUriWithQueryParameters` with `replace: true`. The paginator's `PaginationState` is the page's, not the grid's: its `TotalItemCount` is set from `MatchingCount` after each read, and `CurrentPageIndexChanged` reads that page. The grid gets only the rows read. Everything else (prerender persistence, the single grid for skeleton and rows, the skipped tick, one log line per outage, cancelling on close and logging nothing) is `Repositories.razor`'s, done the same way.

- [ ] **Step 1: Write the failing `DurationTests`:** `Format_FormatsEachLength` `[TestCase]`s from a start at `2026-10-14 02:00:00`: +3 s `0:03`; +2 min 31.9 s `2:31`; +1 h 2 min 3 s `1:02:03`; +26 h 3 min 4 s `26:03:04`; -5 s `0:00` (Review Focus 5); `Format_WithNoCompletedUtc_IsNull`.
- [ ] **Step 2: Write the failing `ScanActivityTests`** (bUnit, `FakeScanRunQueries`, `FakeTimeProvider` at `2026-10-14 12:00 UTC` as in `RepositoriesTests`, persisted state through `AddBunitPersistentComponentState`; query parameters given as component parameters, `Repo` and `Status`):
  - Header: `Render_ShowsTheHeader` (title, subtitle, select label and options, four chips none pressed, `aria-label="Status"`).
  - States: `Render_WhileReading_ShowsTheSkeletonGrid` (four headers, six rows of skeletons, `aria-busy="true"`, `Reading the scan database`, filters disabled, no badge); `Render_WithNoRuns_ShowsNoScansYet` (`0 scan runs`, heading and text, no table, filters enabled); `Render_WhenNoneMatch_SaysSoWithClearFilters` (link `href="/scans"`); `Render_WhenTheReadFails_ShowsTheErrorAndLogsOnce`; `Render_WhenTheRepositoryListFails_ShowsTheError`.
  - Columns: `Render_ShowsEachColumn` (id 4 `ProblemApp`, Completed, started `05:00`, completed `05:00:48`: name, `Kudos Wall`, name tooltip, `7 h ago` with tooltip `2026-10-14 05:00 UTC`, `Completed` badge, `0:48`); `Render_ARunningRun_HasTheSpinnerAndNoDuration` (`-` with `aria-hidden="true"` and `Not finished`); `Render_AFailedRun_HasTheRedLabelledBadge` (`status-failed`, text `Failed`; the row's `tr` and cells carry no `status-` class and no `style` with a colour, so the row is never tinted); `Render_TwinRepositories_ShowTheIdsStart` (rows for ids 1 and 6); `Render_RowsAreNotLinks`.
  - Count: `Render_Counts` `[TestCase]`s: total 1 unfiltered `1 scan run`; 14 unfiltered `14 scan runs`; 3 matching of 14 with a filter `3 of 14 scan runs`.
  - Filters: `Open_WithAQuery_ReadsWithItsFilter` (`Repo` `"3"`, `Status` `["Failed", "Running"]`: `LastFilter` is repository 3 and Running, Failed, in enum order; the select shows `Kudos-Wall · Kudos Wall`; those two chips pressed); `Open_WithAMalformedQuery_KeepsWhatItCanRead` (Review Focus 1); `Open_WithAnUnknownRepository_ReadsAll`; `Open_WithARepositoryThatHasNoRuns_SaysNoneMatch` (Review Focus 4); `Select_ARepository_ReadsAndWritesTheUrl` (`/scans?repo=6`, replace); `Chip_Pressed_ReadsAndWritesTheUrl` then a second chip (`status=Running&status=Failed` in enum order, replace); `Chip_PressedAgain_Unpresses`; `Filter_Changed_GoesBackToTheFirstPage` (`LastSkip` 0); `Navigate_ToTheBarePage_ClearsTheFiltersAndReads` (Review Focus 2: set parameters to none, `LastFilter` is `All`, no chip pressed); `Filter_ChangedWhileAReadRuns_ShowsOnlyTheNewFiltersRows` (Review Focus 3). URL tests read `BunitNavigationManager.History`, checking `Options.ReplaceHistoryEntry`.
  - Paging: `Render_FiftyMatching_HasNoPaginator`; `Render_FiftyOneMatching_HasAPaginator`; `Page_Two_AsksForTheNextFifty` (`LastSkip` 50, `LastTake` 50).
  - Live: `ReRead_AfterTenSeconds_ReadsAgainWithTheSameFilterAndPage`; `ReRead_WhileTheLastIsStillReading_IsSkipped`; `ReRead_WhenItFails_KeepsTheRowsShowsTheBarAndLogsOnce`; `ReRead_WhenItReadsAgain_RemovesTheBarAndLogsOnce` (`The Scan activity page can read the scan database again`); `Render_AfterPrerendering_UsesThePersistedPage` (`ListCalls` 0); `Render_WhenPersistingSavesThePage`; `Dispose_StopsTheReRead`; `Dispose_WhileAReadRunsThatThenThrows_LogsNothing`.
  - `AppNavTests.Render_ListsHomeRepositoriesThenScanActivity`; `..._OnTheScansPage_MarksScanActivityActive`.
  - `ProgramTests`: `WithFakes` also registers `FakeScanRunQueries` with two runs; `RunAsync_WhenStarted_ServesTheScanActivityRows` (200, a repository name, `2 scan runs`, no `renderer does not have a component`, no `<template type="error">`); `RunAsync_WhenTheScanRunReadIsSlow_StreamsTheLoadingGridThenTheRows` (500 ms answer: `Reading the scan database` before the first name). A `ScansBody` helper as `RepositoriesBody`.
- [ ] **Step 3:** Run: fails to compile, then the behaviour tests fail.
- [ ] **Step 4: Implement** the Interfaces block and How the page reads. Status chips: `FluentToggleButton` with a 10 px dot (`span.dot.status-*`, coloured from the same tokens as the badge) and the label. The visually hidden class is copied into `ScanActivity.razor.css`. README: Scan activity in the pages list, what it shows, its URL filters.
- [ ] **Step 5:** Build and test as before: 0 warnings; all pass; coverage at least 80%.
- [ ] **Step 6:** Commit, `This commit adds the Scan activity page: ...` ending `#134`.

---

### Task 5: The checks by hand (#134)

**Files:** `docs/design/2026-10-14-scan-activity.md` (a dated note after Testing).

- [ ] **Step 1:** Run the dashboard against the local database and open `/scans` in the Browser pane at 1440 px. Expected: as `ScanActivity.dc.html`, with the local 8 or more runs, newest first, durations of a few seconds.
- [ ] **Step 2:** At 1024 px: the nav in the drawer, the toolbar wrapping, the grid scrolling sideways in its box.
- [ ] **Step 3:** Choose a repository, then press Completed. Expected: the rows and count change, the address bar shows `?repo=...&status=Completed`, and Back leaves the page.
- [ ] **Step 4:** Paste `/scans?repo=1&status=Completed` into a new tab. Expected: the same filter.
- [ ] **Step 5:** With `/scans` open, Scan now on `victim-repo` (id 1) from Repositories in another tab and run the scanner on `scan-ondemand` (Issue 3's End to end, steps 3 and 5). Expected: the new run at the top of `/scans` within 10 seconds of the scanner saving it. Running may be missed: local scans take seconds.
- [ ] **Step 6:** Write what each step showed, with any difference, as a dated italic note after the design's Testing section, as Issue 3's design does after End to end.
- [ ] **Step 7:** Build and test as before. Commit, `This commit checks Scan activity by hand: ...` ending `#134`. #134 to Done.
