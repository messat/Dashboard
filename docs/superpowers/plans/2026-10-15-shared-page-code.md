# Issue 4a: Shared page code, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Move the live re-read code that Repositories and Scan activity each copy into one helper, `LiveReader<T>`, and Scan activity's URL handling into `QueryValues` and `FilterAddress`, fixing the lost filter click, with nothing visible changing on either page.

**Architecture:** `LiveReader<T>` is a plain class each page creates in `OnInitializedAsync` and disposes with itself: it owns the stopping token, the read numbering, the reading and outage flags and the timer, and calls back into the page to apply an answer, log, and redraw. Persistence stays in each page. `FilterAddress` wraps the page's `NavigationManager`, remembers the addresses the page writes, and tells `OnParametersSetAsync` when the address it is given is the page's own write coming back.

**Tech Stack:** As Issue 4: .NET 10 Blazor Web App (Interactive Server), Fluent UI Blazor 5.0.0, NUnit, bUnit 2.11.3, `Microsoft.Extensions.TimeProvider.Testing`. No new package.

**Spec:** [docs/design/2026-10-15-shared-page-code.md](../../design/2026-10-15-shared-page-code.md). Read its Decisions, The helper's shape and Testing before starting; this plan cites it as "the design, decision N". The code being moved is `src/Dashboard/Components/Pages/Repositories.razor` and `ScanActivity.razor`; Issue 4's design (`docs/design/2026-10-14-scan-activity.md`) explains Scan activity's rules.

**Scope:** #146 (Task 1), #147 (Task 2), #148 (Task 3), #149 (Tasks 4 and 5). After Task 5, one fresh review of the whole branch, then superpowers:finishing-a-development-branch.

## Global Constraints

- Branch: `feature/146-shared-page-code`, from `develop` at `e1ca7b5`.
- **Commits:** one per task, message starting `This commit` and ending with the task number. Never mention Claude, Opus or any AI tool; no `Co-Authored-By`. Add files by name. **Stop before pushing or opening the pull request.**
- **Board:** `az boards work-item update --org https://dev.azure.com/Blacklight-Internal --id <id> --state <Doing|Done>`. #146 to Doing at Task 1. Each task's work item to Doing at its start and Done at its commit; #149 is Done at Task 5's commit.
- **Code conventions:** as Issues 1 to 4 (RepoScanner ADR-021): sealed or static classes, explicit types, block bodies, `using (...) { }`, no implicit usings, a comment giving the reason for each non-obvious line, citing "Issue 4a design, decision N". Tests: NUnit, `Method_Condition_Result`, `Assert.EnterMultipleScope()`, bUnit through `FluentTestContext.Create()` and `UseInteractiveServer`, `FakeLogger<T>`, `FakeTimeProvider`. Waits on another thread use a condition with a timeout (`WaitForState`, or `SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5))` outside bUnit), never a fixed sleep.
- **Nothing visible changes** (the design, decision 14): markup, styles, copy, log messages and logger categories, `Repositories.PersistedStateKey`, `Repositories.PersistedState(Rows, ReadFailed)`, `ScanActivity.PersistedStateKey`, `ScanActivity.PersistedState(Page, Repositories, ReadFailed)`, `Repositories.ReReadInterval` and `ScanActivity.ReReadInterval` (10 seconds), `ScanActivity.PageSize` (50), the query interfaces, `Program`, the data model.
- **Log lines, unchanged and logged by the page:** Error `Could not read the scan database for the Repositories page`, Information `The Repositories page can read the scan database again`, Error `Could not read the scan database for the Scan activity page`, Information `The Scan activity page can read the scan database again`.
- **Existing tests:** every `RepositoriesTests` and `ScanActivityTests` test passes unchanged, apart from the two `ReRead_WhileTheLastIsStillReading_IsSkipped` tests Task 2 tightens.
- No em dash (U+2014) in any file. British English.
- At the end of each task, `dotnet build Dashboard.sln` has zero warnings and `dotnet test Dashboard.sln` passes with the 80% line coverage gate. 362 tests pass before Task 2. Filtered runs add `-p:CollectCoverage=false`.

## Review Focus

Inputs the design implies but its Testing table does not name, most likely to bite first. Each has its test in the task named.

1. **A link or the nav item clicked while the page's own writes are still coming back** (Task 4): it is not mistaken for an echo, and the writes still on their way are forgotten, so the page follows them to where the browser ends: `FilterAddressTests.IsOwnEcho_ALinkBetweenEchoes_IsNotAnEchoAndForgetsTheRest`.
2. **A chip pressed then unpressed quickly, back to the address the page opened at** (Task 4): the page never wrote that address, so the second write must still navigate: `FilterAddressTests.Write_BackToTheStartingAddress_Navigates`.
3. **An outage passed over from prerendering that is still going on** (Task 3): `Restore(true)` then a failing read logs nothing (the outage was already logged) and stays `Failed`: `LiveReaderTests.Restore_Failed_ThenAFailingRead_LogsNothing`.
4. **The page closed while a re-read is running** (Task 3): the read is cancelled, nothing is logged, and the after-re-read action never runs on a disposed page: `LiveReaderTests.Dispose_WhileAReReadRuns_RunsNothingAfter`.
5. **Applying an answer throws** (Task 3): as today, where `SetPageAsync` runs inside the read's `try`, it counts as a failed read: logged once, `Failed` true: `LiveReaderTests.ReadAsync_WhenApplyingThrows_CountsAsAFailedRead`.

---

### Task 1: Design and plan (#146)

**Files:** `docs/design/2026-10-15-shared-page-code.md` (written, approved 2026-10-15), `docs/superpowers/plans/2026-10-15-shared-page-code.md` (this file).

- [ ] **Step 1:** Set #146 to Doing.
- [ ] **Step 2:** `python -c "import sys; print(sum(open(p, encoding='utf-8').read().count(chr(0x2014)) for p in sys.argv[1:]))" docs/design/2026-10-15-shared-page-code.md docs/superpowers/plans/2026-10-15-shared-page-code.md` prints `0`.
- [ ] **Step 3:** Commit both, `This commit adds the design and implementation plan for the shared page code: ...` ending `#146`.

---

### Task 2: Safety-net tests (#147)

No product code changes. Both new and tightened tests pass on today's code.

**Files:** `tests/Dashboard.Tests/Components/RepositoriesTests.cs`, `tests/Dashboard.Tests/Components/ScanActivityTests.cs`

- [ ] **Step 1:** Set #147 to Doing.
- [ ] **Step 2: Add `RepositoriesTests.Render_AfterPrerendering_KeepsTheTwinsProjectLines`** (the design, decision 12), beside `Render_AfterPrerendering_UsesThePersistedRows` and on its pattern: persist `new Repositories.PersistedState(SampleRepositories.Summaries(CompletedAtFive), ReadFailed: false)`, render, and assert `ListCalls` is 0, the `.project` of `RowOf(page, 6)` is `Kudos Wall · 36c582af`, of `RowOf(page, 1)` is `Kudos Wall · a94e21f6`, and of `RowOf(page, 4)` is `Kudos Wall`.
- [ ] **Step 3: Tighten both `ReRead_WhileTheLastIsStillReading_IsSkipped` tests:** the slow answer returns a different number of rows from the first read (Scan activity: `new ScanRunPage(Runs(4), 4, 4)` against the first read's 3; Repositories: five of the six sample summaries against six), and after `slow.SetResult` the test waits for that row count before asserting the read count, so the wait really waits for the slow read to be drawn. Keep each test's name and its other assertions.
- [ ] **Step 4:** Run `dotnet test Dashboard.sln -p:CollectCoverage=false --filter "FullyQualifiedName~RepositoriesTests|FullyQualifiedName~ScanActivityTests"`: all pass.
- [ ] **Step 5: Check they guard what they say:** temporarily remove the `if (_reading) { continue; }` skip in each page and rerun the two skip tests: each fails; temporarily make `Repositories`' restore path skip `SetRows` and assign `_rows` directly: the restore test fails. Restore both pages exactly (`git diff src` is empty) and record the failing output in the report.
- [ ] **Step 6:** Build and full test as in Global Constraints. Commit, `This commit adds the safety-net tests for moving the pages' re-read code: ...` ending `#147`. #147 to Done.

---

### Task 3: `LiveReader<T>` and both pages on it (#148)

**Files:**
- Create: `src/Dashboard/Components/Shared/LiveReader.cs`
- Modify: `src/Dashboard/Components/Pages/Repositories.razor`, `src/Dashboard/Components/Pages/ScanActivity.razor`
- Test: `tests/Dashboard.Tests/Components/LiveReaderTests.cs` (new)

**Interfaces:**
- Produces, in namespace `Dashboard.Components.Shared` (the design, decisions 2 to 7):
  ```csharp
  public sealed class LiveReader<T> : IDisposable
  {
      public LiveReader(Func<CancellationToken, Task<T>> read, Func<T, Task> apply, Action<Exception> logFailing, Action logReadingAgain);
      public bool Failed { get; }
      public bool Reading { get; }
      public CancellationToken Stopping { get; }
      internal int TicksHandled { get; }
      public void Restore(bool failed);
      public Task ReadAsync();
      public void Start(TimeProvider clock, TimeSpan interval, Func<Func<Task>, Task> invokeAsync, Action afterReRead);
      public void Dispose();
  }
  ```
- `ReadAsync`: takes the next read number and sets `Reading`; calls `read(Stopping)` then, for the newest read only, `apply(answer)`; logs `logReadingAgain` first if `Failed`, then clears `Failed`. Any exception from `read` or `apply` (Review Focus 5): nothing if `Stopping` is cancelled, nothing if overtaken by a newer read, otherwise `logFailing(exception)` only when not already `Failed`, then `Failed = true`. Only the newest read clears `Reading`. Never throws.
- `Start`: one `PeriodicTimer(interval, clock)` looping on `Stopping`; each tick: if `Reading`, skip; else set `Reading` and `_ = invokeAsync(ReReadAsync)`, where `ReReadAsync` awaits `ReadAsync()` and then, unless `Stopping` is cancelled, calls `afterReRead()`. Each tick, read or skipped, then increments `TicksHandled` (`Interlocked`). The loop ends quietly when `Stopping` is cancelled.
- `Dispose`: cancels `Stopping`, disposes the timer and the token source. Idempotent.
- Repositories: `LiveReader<IReadOnlyList<RepositorySummary>>`, read `Queries.ListAsync`, apply `SetRows`, its two log lines, `afterReRead` = `UpdateRequested(); StateHasChanged();`. Restore calls `SetRows(restored.Rows)` then `Restore(restored.ReadFailed)`. Scan now's send and its checks use `Stopping`. `_readFailed` reads become `Failed`; `_reading`, `_timer`, `_stopping`, `ReReadEveryIntervalAsync`, `ReReadAsync` and the read's try/catch go.
- Scan activity: `private sealed record ScanActivityRead(ScanRunPage Page, IReadOnlyList<RepositoryOption> Repositories, ScanRunFilter Filter);` as `T`; read lists the repositories, builds `FilterFor`, lists the page at `_pagination.CurrentPageIndex * PageSize`; apply `SetPageAsync`; its two log lines; `afterReRead` = `StateHasChanged`. Filter and page changes `await` `ReadAsync()`. Restore keeps `SetPageAsync` and then calls `Restore(restored.ReadFailed)`.
- Both pages create the reader at the top of `OnInitializedAsync`, start it in `OnAfterRender(firstRender)` with `work => InvokeAsync(work)`, and dispose it in `Dispose`.

- [ ] **Step 1:** Set #148 to Doing.
- [ ] **Step 2: Write the failing `LiveReaderTests`** with a `FakeTimeProvider`, a read delegate the test controls (a queue of answers or `TaskCompletionSource`s, counting calls), recording apply and log calls, and `invokeAsync` = `work => work()`:
  - `ReadAsync_AppliesTheAnswer`; `ReadAsync_WhenOvertaken_DropsTheOlderAnswer` (first held, second done, first released: one apply, the second's answer; `Reading` false only after the second ends).
  - `ReadAsync_WhenAnOvertakenReadFails_LogsNothing`; `ReadAsync_FailingThreeTimes_LogsOnceAndIsFailed`; `ReadAsync_AfterFailing_LogsReadingAgainOnceAndIsNotFailed`; `ReadAsync_WhenApplyingThrows_CountsAsAFailedRead` (Review Focus 5).
  - `ReadAsync_CancelledByDispose_LogsNothingEvenWhenItThrows` (the read throws `InvalidOperationException` once `Stopping` is cancelled).
  - `Restore_Failed_ThenAGoodRead_LogsReadingAgainOnce`; `Restore_Failed_ThenAFailingRead_LogsNothing` (Review Focus 3).
  - `Start_EachInterval_ReadsAgainAndRunsTheAfterAction`; `Start_AReReadThatFails_StillRunsTheAfterAction`.
  - `Start_TicksDuringASlowRead_AreSkipped`: one read before `Start`; advance the interval (tick 1 starts the held read); advance twice more; `SpinWait.SpinUntil(() => reader.TicksHandled == 3, ...)`; read calls are 2; release the held read; advance once; wait for `TicksHandled == 4`; read calls are 3.
  - `Dispose_StopsTheTimer` (advance after `Dispose`: no read, no after action); `Dispose_WhileAReReadRuns_RunsNothingAfter` (Review Focus 4).
- [ ] **Step 3:** Run `dotnet test Dashboard.sln -p:CollectCoverage=false --filter "FullyQualifiedName~LiveReaderTests"`: fails to compile.
- [ ] **Step 4: Implement `LiveReader<T>`** per the Interfaces block.
- [ ] **Step 5:** Run the `LiveReaderTests`: all pass. Then check the skip test guards the skip (the design, criterion 4): temporarily remove the skip in `LiveReader`, run `Start_TicksDuringASlowRead_AreSkipped` 20 times, and see it fail every run; restore the skip and record the output in the report.
- [ ] **Step 6: Move both pages onto it** per the Interfaces block. Run `--filter "FullyQualifiedName~RepositoriesTests|FullyQualifiedName~ScanActivityTests|FullyQualifiedName~ProgramTests"`: all pass, with `git diff` showing no change under `tests/` beyond `LiveReaderTests.cs`.
- [ ] **Step 7:** Build and full test. Commit, `This commit adds LiveReader, the re-read the Repositories and Scan activity pages now share: ...` ending `#148`. #148 to Done.

---

### Task 4: `QueryValues`, `FilterAddress` and the lost click (#149)

**Files:**
- Create: `src/Dashboard/Components/Shared/QueryValues.cs`, `src/Dashboard/Components/Shared/FilterAddress.cs`
- Modify: `src/Dashboard/Components/Pages/ScanActivity.razor`, `docs/design/2026-10-14-scan-activity.md`
- Test: `tests/Dashboard.Tests/Components/QueryValuesTests.cs`, `FilterAddressTests.cs`, `HeldNavigationManager.cs` (test helper) (new); `ScanActivityTests.cs` (one test added)

**Interfaces:**
- Consumes: Task 3's `LiveReader<T>` in Scan activity.
- Produces, in `Dashboard.Components.Shared` (the design, decisions 8 to 11):
  - `public static class QueryValues`: `int? ParseId(string? value)` (`NumberStyles.None`, invariant); `IReadOnlyList<TEnum> ParseNames<TEnum>(string[]? names) where TEnum : struct, Enum` (matched against `Enum.GetNames`, ignoring case, in the enum's order, each once); `string[]? Names<TEnum>(IReadOnlyList<TEnum> values) where TEnum : struct, Enum` (in the order given; null when empty).
  - `public sealed class FilterAddress`: `FilterAddress(NavigationManager navigation)`; `void Write(IReadOnlyDictionary<string, object?> query)`; `bool IsOwnEcho()`; `internal const int Remembered = 20;`.
- `Write`: the address is `GetUriWithQueryParameters(query)`. It navigates with `replace: true` and remembers the address, unless it equals where the browser will end up: the newest remembered address while any is remembered, else `Navigation.Uri`. Past 20 remembered, the oldest goes.
- `IsOwnEcho`: if `Navigation.Uri` equals a remembered address, forget it and every one remembered before it, and return true; otherwise forget every remembered address and return false (Review Focus 1).
- Scan activity: `ParseRepositoryId` and `QueryStatuses` become `QueryValues.ParseId(Repo)` and `QueryValues.ParseNames<ScanRunStatus>(Status)`; `QueryFor`'s status becomes `QueryValues.Names(statuses)`; `ChangeFiltersAsync` writes through `_address.Write`; `OnParametersSetAsync` returns at once when `_address.IsOwnEcho()`, then compares as now. `_address` is created at the top of `OnInitializedAsync`.
- Test helper `HeldNavigationManager : NavigationManager`: initialised at `http://localhost/scans`; `NavigateToCore` records each address in `Held` without moving; `ReleaseNext()` moves to the oldest held address and raises `LocationChanged` through `NotifyLocationChanged(false)`.

- [ ] **Step 1:** Set #149 to Doing.
- [ ] **Step 2: Write the failing `QueryValuesTests`:** `ParseId` `[TestCase]`s: `"3"` is 3; `"-3"`, `" 3"`, `"3.0"`, `"abc"`, `""` and null are null. `ParseNames<ScanRunStatus>`: `["failed"]`, `["Failed"]` and `["FAILED"]` are `[Failed]`; `["1", "Nope", "Running"]` is `[Running]`; `["Failed", "Running", "failed"]` is `[Running, Failed]`; null is empty. `Names`: `[Running, Failed]` is `["Running", "Failed"]`; empty is null.
- [ ] **Step 3: Write the failing `FilterAddressTests`** against `HeldNavigationManager`:
  - `IsOwnEcho_EachWriteEchoedInOrder_IsAnEcho` (A, B, C written; released one by one; each `IsOwnEcho` true).
  - `IsOwnEcho_AnOlderEchoAfterNewerWrites_IsAnEchoAndForgetsOnlyUpToIt` (A, B, C written; at A: true; at B: true).
  - `IsOwnEcho_AnAddressNeverWritten_IsNotAnEcho`; `IsOwnEcho_ALinkBetweenEchoes_IsNotAnEchoAndForgetsTheRest` (Review Focus 1: A, B written; at `/scans?repo=2`: false; at A: false; at B: false).
  - `Write_WhereTheBrowserWillEndUp_DoesNotNavigate` (A written twice: one held); `Write_BackToTheStartingAddress_Navigates` (Review Focus 2: from `/scans`, write `?status=Running`, then the bare `/scans`: two held).
  - `Write_PastTwentyRemembered_ForgetsTheOldest` (21 writes; at the first address: false; at the second: true).
- [ ] **Step 4: Write the failing page test `ScanActivityTests.Chips_ClickedFasterThanTheirEchoes_AllStand`** (the design, decision 11): register a `HeldNavigationManager` as the context's `NavigationManager` after `FluentTestContext.Create()`, render `/scans` and wait for the first read; click Running, Failed and Completed; release the three echoes in order; assert all three chips pressed, `queries.LastFilter.Statuses` is `[Running, Completed, Failed]`, and the address is `/scans?status=Running&status=Completed&status=Failed`. Run it against today's page first: it fails, showing the lost click. If bUnit 2.11.3 will not supply `[SupplyParameterFromQuery]` values from a `NavigationManager` of the test's own, stop at this step and report DONE_WITH_CONCERNS with what was tried; `FilterAddressTests` and Task 5's check by hand then carry criterion 2.
- [ ] **Step 5:** Run the new tests: they fail.
- [ ] **Step 6: Implement** `QueryValues`, `FilterAddress` and Scan activity's changes per the Interfaces block.
- [ ] **Step 7:** Run `--filter "FullyQualifiedName~QueryValuesTests|FullyQualifiedName~FilterAddressTests|FullyQualifiedName~ScanActivityTests"`: all pass, the existing `ScanActivityTests` unchanged.
- [ ] **Step 8: Issue 4's known limitation** (the design, decision 13): in `docs/design/2026-10-14-scan-activity.md`'s Known limitations, remove the bullet beginning `Filter changes made faster than the server answers`, and add at the end of the section: `*2026-10-15 (#149): fast filter changes no longer flicker or lose a click: the page ignores its own address updates when they come back (Issue 4a design, decision 9).*`
- [ ] **Step 9:** Build and full test. Commit, `This commit adds QueryValues and FilterAddress and moves Scan activity's URL filters onto them, so filter clicks faster than the server answers are no longer lost: ...` ending `#149`.

---

### Task 5: Checks by hand (#149)

Run in the Browser pane against the local database, by whoever can drive the browser; results recorded by the implementer.

**Files:** `docs/design/2026-10-15-shared-page-code.md` (a dated note after Testing).

- [ ] **Step 1:** `/repositories` and `/scans` at 1440 px look as before (compare with the screenshots in Issue 4's check by hand), and a Scan now with the scanner run on `scan-ondemand` shows the new run on both pages within 10 seconds, without a reload.
- [ ] **Step 2:** On `/scans`, click Running, Failed and Completed as fast as possible: all three stay pressed, the count and rows match, and the address bar ends `?status=Running&status=Completed&status=Failed`. Repeat five times.
- [ ] **Step 3:** With a filter set, click the Scan activity nav item: the filters clear. Paste `/scans?repo=1&status=Completed` into a new tab: it opens filtered.
- [ ] **Step 4:** The dashboard's log holds no Error and no new Warning.
- [ ] **Step 5:** Write what each step showed as one dated italic paragraph after the design's Testing section, `*After #149, <date>: ...*`, as Issue 4's design has it.
- [ ] **Step 6:** Build and full test. Commit, `This commit checks the shared page code by hand: ...` ending `#149`. #149 to Done.
