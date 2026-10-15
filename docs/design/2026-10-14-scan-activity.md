# Issue 4: Scan activity (design)

- **Status:** Approved by Muhammad, 2026-10-14, who asked to go straight to the design, so the decisions below were the designer's calls, approved as written rather than agreed point by point in a discussion
- **Date:** 2026-10-14
- **Work item:** Issue 4, #131 (tasks #133 and #134), under the epic Blazor Server dashboard (#85). Was Issue 5 before the renumbering of 2026-10-13
- **Branch:** `feature/131-scan-activity`, cut from `feature/86-scan-now` because it reuses Issue 3's code, which is not yet merged. It moves onto `develop` once Issue 3's pull request is completed
- **Visual spec:** `docs/design/mockups/` (`ScanActivity.dc.html`, `ScanActivityLoading.dc.html`, `ScanActivityEmpty.dc.html`, `RepositoriesError.dc.html` for the error state, the Scan activity rows in `Components.dc.html`, and the `n-scans` note in `canvas.json`)

## Purpose

A developer should be able to see that the scanner is running and which runs failed, without opening the database or the logs. Today the Repositories page shows only each repository's latest run. This Issue adds a Scan activity page at `/scans`, listing every scan run, newest first, with filters for repository and status.

```
[ScanRuns] --join--> [Repositories]
     |
     +-- IScanRunQueries: one page of 50, filtered, newest first        #133
              |
              v
     [/scans]  Repository | Started | Status | Duration                #134
       ^  filters in the URL: ?repo=3&status=Failed
       +-- re-read every 10 s while open, as Repositories
```

It reads and never writes. Nothing changes for the scanner, the queue or the schema.

## Success criteria

From Issue 4 (#131):

1. Scan runs show newest first with repository, started, status and duration.
2. The grid filters by repository and status.
3. A failed run stands out with a red, labelled badge.
4. The page has its loading, empty and error states, and writes nothing.

Criterion 3 means the badge only, never a tinted row (`canvas.json`, `n-scans`). Criterion 4 is checked by the code: the page's only dependency on the database is `IScanRunQueries`, whose methods only read.

## Decisions

Every decision was proposed here and approved on 2026-10-14. Where a decision follows the mockups or an earlier Issue, the reason says so.

| # | Question | Decision | Reason |
|---|---|---|---|
| 1 | What the page shows | `/scans`, from `ScanActivity.dc.html`: one row per `ScanRuns` row, with the columns Repository, Started, Status and Duration. Title "Scan activity". Subtitle "Every scan run, newest first, so you can see the scanner is alive and which runs failed." | The mockup. Its subtitle's second sentence, "Click a row to see that repository's findings.", comes in Issue 5 with the row click (decision 15) |
| 2 | Order | Newest `StartedUtc` first, then highest `Id` first on a tie. Columns are not sortable | The brief and mockup say newest first. The tie-break stops rows swapping places between re-reads (Issue 3 design, decision 13) |
| 3 | Which runs | Every run, whatever its trigger (`Nightly` or `OnDemand`), including runs of local folder rows (`ProjectName` `Local`) | It is a history of everything the scanner did. Leaving local rows in keeps the repository list here the same as on Repositories (Issue 3 design, decision 9a) |
| 4 | The Repository cell | The name in semibold, the project underneath in 12 px muted, and a tooltip on the name: `Azure DevOps ID {guid}`. When another repository has the same name **and** project, the line underneath also shows the first 8 characters of the Azure DevOps ID, as `Kudos Wall · 36c582af`. Not a link (decision 15) | Issue 3 design, decision 14. The local database has two `victim-repo` rows in `Kudos Wall`. The rule moves out of `Repositories.razor` into one shared helper that both pages use. Here it is worked out from `ListRepositoriesAsync`'s list (decision 9), not from the page of runs, so it holds when the other repository has no run on the page |
| 5 | Started | Relative, as `7 h ago`, with the UTC time as `2026-10-12 02:05 UTC` in a tooltip, from Issue 3's `RelativeTime`. Recomputed on each re-read | The brief's rule for times. Issue 3 design, decision 15 |
| 6 | The status badge | The same badge as Repositories' Last scan: Running in Fluent's brand colours with the tiny spinner, Completed green, PartiallyCompleted amber with dark text, Failed red, each from Issue 2's `--dash-status-*` variables and always labelled. It moves out of `Repositories.razor` into a shared `ScanStatusBadge` component in `Components/Shared/`, with its styles, and Repositories uses it unchanged | One badge, one look. Repositories' tests pass as they are, which shows the move changed nothing |
| 7 | Duration | `CompletedUtc` minus `StartedUtc`, rounded down to whole seconds, as `m:ss` (`0:03`, `0:48`, `2:31`), or `h:mm:ss` from an hour up. A negative gap (two clocks that disagree) shows `0:00`. With no `CompletedUtc`, which is every Running run, the cell shows `-`, read out to screen readers as "Not finished" | `canvas.json`, `n-scans`: "m:ss once EndedUtc is mapped". The column is `CompletedUtc` in RepoScanner. The local scans of 2026-10-14 take 1 to 12 seconds, so seconds matter. The mockup draws a long dash; a hyphen is used instead |
| 8 | The data model | `ScanRun` gains `DateTime? CompletedUtc`, the only new column. `ScanDatabaseSchema.ExpectedMigration` is unchanged: RepoScanner has no migration after `20260924190222_InitialCreate`. No migration from the dashboard | The work item, and DASH-ADR-001. RepoScanner's `ScanRunConfiguration` maps it as an optional `datetime2`, the same as `StartedUtc` |
| 9 | The query | A new `IScanRunQueries`, the name the brief gives it, backed by `ScanRunQueries`, a singleton. `ListAsync(ScanRunFilter filter, int skip, int take, CancellationToken)` returns a `ScanRunPage`: the rows, `MatchingCount` (runs that match the filter) and `TotalCount` (all runs). Each row has the run's `Id`, `Status`, `StartedUtc` and `CompletedUtc`, and its repository's `Id`, `AzureDevOpsId`, `ProjectName` and `Name`. `ListRepositoriesAsync(CancellationToken)` returns every repository for the select (decision 10), sorted as Repositories sorts them. Filtering, ordering and paging run in SQL. A new short-lived context per call, no tracking | The work item ("filtered by repository and status"). As `RepositoryListQueries` (Issue 3 design, decision 23). Pages depend on interfaces so bUnit tests give them fakes |
| 10 | The filters | In `PageHeader`'s `Filters`, as the mockup draws them. **Repository:** a `FluentSelect`, labelled "Repository", with "All repositories" first, then one option per repository, labelled as decision 4 writes the cell (`victim-repo · Kudos Wall · 36c582af` when needed). **Status:** four `FluentToggleButton`s, Running, Completed, PartiallyCompleted and Failed, each with a 10 px dot in its badge colour and its label, in a group labelled "Status". None pressed shows every status; one or more pressed shows runs with any of those statuses | `canvas.json`, `n-scans`, and the mockup's `aria-pressed` chips. All repositories are offered, not only those with runs, so the list matches Repositories |
| 11 | Filters in the URL | `/scans?repo={Id}&status=Failed&status=Running`, where `repo` is the `Repositories.Id` and `status` repeats for each pressed chip. The page reads them when it opens, and writes them on each change, replacing the history entry, so Back leaves the page rather than undoing filters one by one. A value that is not a known repository `Id` or a status name is ignored. Changing a filter goes back to the first page | The brief: filters live in the URL so links can be shared. Home's Needs attention links a failed run to `/scans?repo=` (`Components.dc.html`, Issue 6), so this page has to understand that link |
| 12 | The count | Beside the filters: `14 scan runs`, `1 scan run`, `0 scan runs`; with a filter on, `3 of 14 scan runs` | The mockup, and Repositories' `2 of 7 repositories` (Issue 3 design, decision 12) |
| 13 | Paging | 50 runs a page, read a page at a time (`skip` and `take`). Fluent's `FluentPaginator` under the grid, shown only when more than 50 runs match. The page number is not in the URL | The brief: "paginated past 50 rows"; the mockup: "Older runs page in 50 at a time". The table only grows, by about 7 runs a night plus each Scan now, so reading all of it every 10 seconds would get slower forever |
| 14 | Keeping it live | While the page is open and connected it re-reads the current page, with the current filters, and the repository list, every 10 seconds, exactly as Repositories does (Issue 3 design, decision 2 and The page's re-read): a `PeriodicTimer` on the injected `TimeProvider`, a tick still reading when the next is due is skipped, and prerendering reads once and persists the result to the interactive render. On page 2 or later, new runs push rows down by one each | A Running run should turn Completed or Failed without a reload, which is how the page shows the scanner is alive |
| 15 | Row click | Rows are not clickable in this Issue. Issue 5 makes each row open `/findings?repo={Id}` and adds the subtitle's second sentence | No link leads to a dead end (Issue 2 design, decision 2; Issue 3 design, decision 11). The work item says so for this task |
| 16 | Loading | `ScanActivityLoading.dc.html`: the grid with its four column headers and six shimmering skeleton rows, marked busy, with "Reading the scan database" in the count's place and the filters disabled. One grid whose items change from the skeleton rows to the rows read, never two grids swapped | The mockup. Issue 3 found that a `FluentDataGrid` first drawn in a streamed update ends the page in "The renderer does not have a component" (55e584f) |
| 17 | Empty | With no scan runs at all, `ScanActivityEmpty.dc.html`: `0 scan runs`, then a panel, "No scans yet", "The nightly job adds a row the first time it runs. Scan now on a repository adds one straight away." The filters stay enabled | The mockup |
| 18 | Empty with filters | When runs exist but none match: a panel, "No scan runs match these filters.", with a "Clear filters" link to `/scans` | An empty grid looks like a broken read (Issue 3 plan, Review Focus 2). The brief gives Findings the same pattern |
| 19 | Errors | As Repositories (Issue 3 design, decision 25). The first read failing shows the error state of `RepositoriesError.dc.html`: "Can't read the scan database right now. The error is in the log. Trying again every 10 seconds." A re-read failing after rows are shown keeps the rows and shows the same text in an error message bar above the grid, until a read succeeds. One Error line when reading starts failing, `Could not read the scan database for the Scan activity page`, with the exception, and one Information line when it reads again. A read the page cancelled when it closed is not logged | One line per outage keeps the log readable. Stale rows with a clear warning beat a blank page. Issue 3 found `SqlClient` can report a cancelled command as a `SqlException` (d1b000f) |
| 20 | Row size | `DataGridRowSize.Medium`, 44 px | As Repositories: v5's sizes are 24, 32, 44 and 58 px, with no 36, and the two-line Repository cell needs about 42 px |
| 21 | Nav | A Scan activity item after Repositories, `/scans`, with Fluent's History icon, outlined at rest and filled when selected. Issue 5 puts Findings between them, as the brief orders them | Issue 2 design, decision 2. `Shell.dc.html` names the History icon |
| 22 | Home's Needs attention | Nothing here. Issue 6 lists repositories whose latest run Failed, which `RepositoryListQueries` already reads, and links each to this page with `?repo=` (decision 11) | The work item's "Failed runs also feed Home's Needs attention list (Issue 6)" is Issue 6's work |
| 23 | New packages and ADRs | None. The page applies DASH-ADR-001 and DASH-ADR-002 | Nothing new is chosen |
| 24 | Where this document lives | `docs/design/`, and the plan in `docs/superpowers/plans/` | As Issues 1 to 3 |

## Project layout

```
src/Dashboard/
  Data/
    ScanRun.cs                                             + CompletedUtc                     #133
    ScanRunFilter.cs, ScanRunPage.cs, ScanRunRow.cs,
    IScanRunQueries.cs, ScanRunQueries.cs                  the page's read                    #133
  Components/
    Pages/ScanActivity.razor, .razor.css                   the page                           #134
    Pages/Repositories.razor, .razor.css                   uses the shared badge and label    #134
    Shared/ScanStatusBadge.razor, .razor.css               the badge, moved                   #134
    Shared/RepositoryLabel.cs                              decision 4's rule, moved           #134
    Layout/AppNav.razor                                    + Scan activity                    #134
  Program.cs                                               registers ScanRunQueries           #133

tests/Dashboard.Tests/
  Data/ScanRunQueriesTests, FakeScanRunQueries (test helper), DashboardDbContextTests          #133
  Components/ScanActivityTests, ScanStatusBadgeTests, AppNavTests                              #134
  Components/RepositoriesTests                                                                 unchanged
  ProgramTests                                                                                 updated

README.md                                                  the Scan activity page             #134
```

Classes are `sealed` or `static` and follow RepoScanner ADR-021, as in Issues 1 to 3. Names are proposals; the builder may change them.

## Testing

Each task is written test first. `dotnet test` still needs no SQL Server, no Azurite and no network beyond `127.0.0.1`.

| Task | Tests |
|---|---|
| #133 | `ScanRunQueriesTests` on SQLite, as Issue 1's model is tested: newest first, highest `Id` on a tie; each row's repository name, project and Azure DevOps ID; filter by repository; by one status and by several; no statuses means all; `skip` and `take`; `MatchingCount` and `TotalCount` with and without a filter; `CompletedUtc` read, and empty for a Running run; `ListRepositoriesAsync` in Repositories' order. `DashboardDbContextTests`: `CompletedUtc` is mapped and optional. `ProgramTests`: `IScanRunQueries` is registered once |
| #134 | `ScanActivityTests` (bUnit, fake queries, fake clock): loading, with the headers, six skeleton rows, "Reading the scan database" and no rows; empty; empty with filters, with the Clear filters link; the first read failing; a re-read failing keeps the rows, one Error per outage and one Information when it reads again; a read cancelled on closing logs nothing. Each column: the relative time and its tooltip, each status's badge and label, the spinner on Running only, durations `0:03`, `2:31` and `1:02:03`, `-` while Running, `0:00` for a negative gap, and two same-named repositories told apart. Filters: the select's options and labels, the chips' `aria-pressed`, `?repo=3&status=Failed&status=Running` read on opening, a change written to the URL and sent to the query, unknown values ignored, a change going back to page 1. The count: `1 scan run`, `14 scan runs`, `3 of 14 scan runs`. Paging: no paginator at 50, a paginator at 51, page 2 asking for `skip` 50. The 10-second re-read keeps the filters and page. Rows are not links. `ScanStatusBadgeTests`: each status's label and class, the spinner on Running only. `AppNavTests`: Home, Repositories, then Scan activity, active on `/scans`. `ProgramTests`: the served `/scans` holds its rows and no renderer error, for a quick read and for a slow one that streams the loading grid first |

By hand, in the Browser pane, after #134, against the local database (8 runs on 2026-10-14, all Completed): at 1440 px against `ScanActivity.dc.html` and at 1024 px; each filter, and the URL it writes; `/scans?repo=1&status=Completed` pasted into a new tab; and a Scan now from Repositories, then `/scans` showing the new run within 10 seconds of the scanner saving it. The local scans take seconds, so Running may not be seen, as in Issue 3's check; the tests cover it. The local database has no Failed or PartiallyCompleted run, so those badges are checked in the tests only. What each showed goes in the pull request.

The 80% line coverage gate on `Dashboard` is run before the pull request is completed (RepoScanner ADR-029).

*After #134, 2026-10-15: all five checks were run by hand in the Browser pane against SQL Server Express, Azurite and the scanner, and passed, with no difference from the design; the Running state was seen this time, unlike Issue 3's check. At 1440 px `/scans` drew as `ScanActivity.dc.html`: the Repository select showing "All repositories", the four chips with their dots, "8 scan runs" and 8 Completed rows newest first, with durations from `0:00` to `0:12` in monospace, and the two `victim-repo` repositories told apart as `Kudos Wall · a94e21f6` and `Kudos Wall · 36c582af`. At 1024 px the hamburger showed and the nav moved into the drawer, the toolbar held on one line and neither the page nor the grid scrolled sideways (the grid 967 px wide, nothing hidden), and the same held at about 800 px, so neither the toolbar wrapping nor the grid scrolling in its box was needed. Choosing `victim-repo · Kudos Wall · a94e21f6` gave "3 of 8 scan runs" and `/scans?repo=1`, and pressing Completed gave `/scans?repo=1&status=Completed` with only Completed pressed; the history length did not grow with either change, and Back went straight to Home. The same link pasted into a new tab gave the same select text, chip and 3 rows, and clicking Scan activity in the nav while filtered went to `/scans` with the filters cleared, as designed. Scan now on `victim-repo` showed Requested and the toast, and the scanner saved run 1001 as Completed (OnDemand) about 5 seconds later; `/scans`, left open in another tab, showed the new run at the top as Running, "just now", with `-` read as "Not finished", and on the next re-read as Completed with `0:05`, without a reload, the count going from 8 to 9. Run afterwards, with the ninth run in place, `/scans?status=Running&status=Completed` gave "9 of 9 scan runs", so the filter on two statuses runs against SQL Server, and `/scans?status=failed&repo=abc&status=1` opened without an error with Failed alone pressed (the name read ignoring case, the number and the unknown repository ignored), "All repositories", "0 of 9 scan runs" and "No scan runs match these filters." with Clear filters linking to `/scans`. The dashboard logged no errors; its only warning was ASP.NET Core's "Failed to determine the https port for redirect", which the http launch profile always gives. Not checked by hand: the Failed and PartiallyCompleted badges and dots, since the local database has no such run; the paginator, since there are fewer than 51 runs; and the error state, since it needs SQL Server Express stopped while the dashboard runs, which takes an administrator; the tests and the served-page tests cover all three. Azurite and the dashboard were stopped after the checks.*

## Order of work

One task at a time, a commit each, whose message starts "This commit" and ends with its task number:

1. **#131** This design document, and the implementation plan.
2. **#133** `CompletedUtc` in the data model, and `IScanRunQueries` with its tests.
3. **#134** The shared badge and label moved out of Repositories, the Scan activity page and its states, the nav item, the README, and the checks by hand.

## Not in Issue 4

| Item | Where it is on the board |
|---|---|
| Row click to a repository's findings, and the subtitle's second sentence | Issue 5, Findings (#123) |
| Home's Needs attention list, and its links here | Issue 6, Home (#132) |
| A failed run's `ErrorMessage` on the page | Not planned in this release: neither the work item nor the mockups show it, and what it can contain has not been checked against the rule that the dashboard never shows a secret |
| A Trigger column, Nightly or On demand | Not planned: the mockup has no such column |
| Sortable columns, and the page number in the URL | Not planned (decisions 2 and 13) |

## Known limitations

- On page 2 or later, each new run moves the rows down by one, so a row can slip onto the next page between re-reads.
- A run left Running by a crash shows Running, with `-` for its duration, until the scanner takes it over about 65 minutes later (RepoScanner ADR-027).
- Locally every scan takes a few seconds, so the Running state is rarely seen by hand.
- Filter changes made faster than the server answers can trip over the page's own address updates: two changes in quick succession can briefly unpress a chip and read twice, and three can lose one of them, though the page always ends matching its address. Tracking the addresses the page has written is planned with the shared page code, before Findings.
- When a read fails just after a filter or page change, the error bar shows above the previous filter's rows until a read succeeds.
