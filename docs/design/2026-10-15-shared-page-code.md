# Issue 4a: Shared page code (design)

- **Status:** Approved by Muhammad, 2026-10-15, who asked to go straight to the design, so the decisions below were the designer's calls, approved as written rather than agreed point by point in a discussion
- **Date:** 2026-10-15
- **Work item:** Issue 4a, #146 (tasks #147, #148 and #149), under the epic Blazor Server dashboard (#85). Ordered after Issue 4 and before Issue 5 in Sprint 3 - Dashboard
- **Branch:** `feature/146-shared-page-code`, from `develop` at `e1ca7b5` (PR 22, Issue 4, merged)
- **Source:** Issue 4's final whole-branch review (PR 22): its Ruling 6 and Ruling 8, and its Minor 1 on lost filter clicks

## Purpose

The Repositories page (Issue 3) and the Scan activity page (Issue 4) each carry their own copy of the code that keeps a page live: a re-read every 10 seconds, a tick skipped while a read runs, one log line per outage, a read cancelled when the page closes. The two copies already differ: Scan activity numbers its reads so an older answer never overwrites a newer one, and Repositories does not. Scan activity also keeps its filters in the URL, and has one known fault there: three filter clicks inside one server round trip can lose one.

Findings (Issue 5) needs both: a live grid, and URL filters for `repo`, `severity`, `type`, `status` and a typed search `q`, which writes the URL on every keystroke and would hit the lost-click fault constantly. This Issue moves the shared parts into small pieces both pages use, before Findings makes a third copy, and fixes the lost click on the way.

```
Now                                   After
[Repositories]  own re-read copy      [Repositories]  --+--> [LiveReader]     re-read, numbering, outages   #148
[Scan activity] own re-read copy      [Scan activity] --+
                own URL handling                        +--> [QueryValues]    parse ids and status names    #149
                                                        +--> [FilterAddress]  write the URL, ignore echoes  #149
```

Nothing anyone can see changes on either page.

## Success criteria

From Issue 4a (#146):

1. Repositories and Scan activity use one shared piece for the re-read, read numbering, outage logging and cancelling on close; neither page keeps its own copy.
2. Scan activity's URL filters go through the shared piece, and a test shows fast filter clicks are never lost.
3. A test shows a Repositories page restored from prerendering keeps its twin project lines.
4. The skipped-tick tests fail every run when the skip is removed.
5. Every other Repositories and Scan activity test passes unchanged.
6. The lost-click line leaves the Known limitations of `docs/design/2026-10-14-scan-activity.md`.

Criterion 5 is the proof that nothing visible changed. It is why decision 4 leaves persistence in each page: the tests reach `Repositories.PersistedStateKey`, `Repositories.PersistedState`, `ScanActivity.ReReadInterval` and `ScanActivity.PageSize` by name.

## Decisions

Every decision was proposed here and approved on 2026-10-15. #148's title on the board was narrowed to match decision 4 the same day.

| # | Question | Decision | Reason |
|---|---|---|---|
| 1 | Base class or helper | A helper each page creates and owns, not a base class. Pages stay `ComponentBase` | Issue 4's final review. A base class would tie every page to one lifecycle order; a helper is tested on its own without rendering a page |
| 2 | The re-read helper | `LiveReader<T>` in `Components/Shared/`, `sealed`, `IDisposable`. `T` is what one read gives the page: `IReadOnlyList<RepositorySummary>` for Repositories, and for Scan activity a small record of the page of runs, the repository list and the filter read with | One piece for criterion 1. Generic, so each page keeps its own types |
| 3 | What the page gives it | At construction: the read (`Func<CancellationToken, Task<T>>`), what to do with a newest answer (`Func<T, Task>`), and two log callbacks, one for the first failure of an outage (`Action<Exception>`) and one for reading again (`Action`). At `Start`, from `OnAfterRender(firstRender)`: the `TimeProvider`, the interval, the page's `InvokeAsync`, and what to do after each re-read, successful or not (`Action`, normally `StateHasChanged`) | The page keeps its own log lines and logger category, so `FakeLogger<Repositories>` and `FakeLogger<ScanActivity>` see exactly what they see now, and every message stays the constant template it is now. Repositories' after-re-read action also runs its Requested update, as today |
| 4 | Persisting the prerendered read | Stays in each page: its key, its `PersistedState` record and its restore. The page tells the helper what it restored with `Restore(bool failed)`, so an outage passed over from prerendering is not logged twice and its recovery is logged once | Each page persists a different shape, and criterion 5 pins the names. Moving it would save about fifteen lines a page and change every persistence test. #148's title lists the persisted read; this decision narrows it |
| 5 | What the helper owns | The stopping token (`Stopping`, cancelled on `Dispose`), the timer, the read numbering, the reading flag (`Reading`), the outage flag (`Failed`). `ReadAsync()` reads now: first read, filter change, page change. Each read takes the next number; an answer or an exception from a read overtaken by a newer one is dropped; a read the page cancelled by closing logs nothing, whatever exception it ends in; only the newest read clears `Reading`; a tick while `Reading` is skipped, not queued | Scan activity's version, which does everything Repositories' does (Issue 4's final review). Repositories gains numbering, which changes nothing for it today: it has one read in flight at a time |
| 6 | Scan now's sends on Repositories | Use the helper's `Stopping` token, as they use the page's own token today | One token cancelled when the page closes, as now |
| 7 | Making the skip test deterministic | `LiveReader<T>` counts the ticks it has handled, read or skipped, in an `internal` property for tests. Its own tests wait on that count, so "the ticks during a slow read were skipped" is asserted after the ticks are known to have run, every run. The two page tests keep their names; #147 tightens them as far as today's code allows (the slow answer gives a different row count, so the wait really waits) | Issue 4's final review found the page tests' first assertion races the timer's thread-pool continuation. A count the helper owns is the only signal that a skipped tick happened |
| 8 | URL value parsing | `QueryValues` (static) in `Components/Shared/`: `int? ParseId(string? value)` (digits only, so a sign, space or word is no id) and `IReadOnlyList<TEnum> ParseNames<TEnum>(string[]? names)` (by name ignoring case, never by number, unknown names ignored, in the enum's order, each once), and `string[]? Names<TEnum>(IReadOnlyList<TEnum> values)` (null when empty, so the key leaves the URL) | Scan activity's rules from Issue 4 (its plan's Review Focus 1), which Findings needs for `severity`, `type` and `status` |
| 9 | The lost click | `FilterAddress`, owned by the page, given its `NavigationManager`. `Write(query)` builds the address with `GetUriWithQueryParameters`, remembers it as written and not yet seen back, and navigates with `replace: true`, unless the address equals where the browser will end up: the newest address still remembered, or the current address when none is. `IsOwnEcho()`, called first in `OnParametersSetAsync`, is true when the current address is one still remembered: it forgets that one and every one written before it, and the page ignores the parameters. Otherwise the page compares the URL's filters with its own, as now and forgets every address it remembers: an outside navigation that arrives first was applied first, so any write still on its way lands after it and is followed like a link | The fault: the page's own write comes back later as a navigation, and with clicks faster than the round trip, an early echo looks like a new filter and overwrites a later click. Matching on the exact address written recognises an echo whatever the page's filters are by then. A link or the nav item never matches, so it is still adopted (Issue 4 plan, Review Focus 2) |
| 10 | Bounding what is remembered | At most 20 addresses; the oldest goes first | Every write echoes once, so the list empties itself; the cap only guards a write whose echo never comes |
| 11 | Testing the lost click on the page | `FilterAddressTests` prove the matching on their own. The page test clicks three chips with the echoes held back and then released in order, as a real circuit delivers them, and all three filters stand. bUnit's navigation manager answers at once, so the test holds the echoes back with a `NavigationManager` of its own, or by replaying the earlier addresses after the clicks; the builder picks whichever bUnit 2.11.3 supports | Criterion 2. In bUnit as configured today the echo arrives before the next click, so the fault cannot show without holding echoes back |
| 12 | The restore test on Repositories | `RepositoriesTests.Render_AfterPrerendering_KeepsTheTwinsProjectLines`: the six sample repositories persisted, the two `victim-repo` rows shown as `Kudos Wall · 36c582af` and `Kudos Wall · a94e21f6` with no read | Criterion 3. Since Issue 4, `SetRows` on restore is the only path that gives a restored page its twins, and every real page view takes it |
| 13 | The known limitation | #149 removes the lost-click bullet from Issue 4's design and adds a dated italic note under its Known limitations pointing to this document | Criterion 6, with the history kept where a reader of Issue 4 will look |
| 14 | What does not change | Markup, styles, copy, log messages and categories, `PersistedState` shapes and keys, `ReReadInterval`, `PageSize`, the query interfaces, `Program`, the data model, `StatusFooter` | Criterion 5. `StatusFooter` persists one read and never re-reads, so it has nothing to share |
| 15 | New packages and ADRs | None | Nothing new is chosen |
| 16 | Where this document lives | `docs/design/`, and the plan in `docs/superpowers/plans/` | As Issues 1 to 4 |

## The helper's shape

Names are proposals; the builder may change them.

```csharp
// Components/Shared/LiveReader.cs
public sealed class LiveReader<T> : IDisposable
{
    public LiveReader(Func<CancellationToken, Task<T>> read, Func<T, Task> apply, Action<Exception> logFailing, Action logReadingAgain);

    public bool Failed { get; }
    public bool Reading { get; }
    public CancellationToken Stopping { get; }
    internal int TicksHandled { get; }   // for tests (decision 7)

    public void Restore(bool failed);                    // decision 4
    public Task ReadAsync();                             // decision 5
    public void Start(TimeProvider clock, TimeSpan interval, Func<Func<Task>, Task> invokeAsync, Action afterReRead);
    public void Dispose();
}

// Components/Shared/QueryValues.cs          decision 8
// Components/Shared/FilterAddress.cs        decision 9: Write(IReadOnlyDictionary<string, object?> query), IsOwnEcho()
```

A page then reads, in outline:

```
OnInitializedAsync:  register persisting; restore -> _live.Restore(failed), or await _live.ReadAsync()
OnParametersSetAsync (Scan activity):  if _address.IsOwnEcho() return; else compare and adopt, as now
OnAfterRender(first):  _live.Start(Clock, ReReadInterval, InvokeAsync, StateHasChanged)
a filter change:  set filters; _address.Write(query); await _live.ReadAsync()
Dispose:  _live.Dispose(); _persisting.Dispose()
```

## Project layout

```
src/Dashboard/Components/
  Shared/LiveReader.cs                     the re-read helper                    #148
  Shared/QueryValues.cs                    URL value parsing                     #149
  Shared/FilterAddress.cs                  URL writes and their echoes           #149
  Pages/Repositories.razor                 uses LiveReader                       #148
  Pages/ScanActivity.razor                 uses LiveReader, QueryValues and
                                           FilterAddress                         #148, #149

tests/Dashboard.Tests/Components/
  RepositoriesTests                        + the restore test; skip test tightened    #147
  ScanActivityTests                        skip test tightened; + the lost-click test #147, #149
  LiveReaderTests                          the helper on its own, fake clock          #148
  QueryValuesTests, FilterAddressTests                                                #149

docs/design/2026-10-14-scan-activity.md    lost-click limitation removed, dated note  #149
```

## Testing

Each task is written test first. `dotnet test` still needs no SQL Server, no Azurite and no network beyond `127.0.0.1`. 362 tests pass before #147.

| Task | Tests |
|---|---|
| #147 | `RepositoriesTests.Render_AfterPrerendering_KeepsTheTwinsProjectLines` (decision 12). Both `ReRead_WhileTheLastIsStillReading_IsSkipped` tests: the slow answer gives a different row count from the first, and the test waits for that count before its second assertion. Both pass on today's code; no product code changes |
| #148 | `LiveReaderTests` with a fake clock and fake read: the first read applies its answer; a newer read's answer stands when an older one finishes after it; an overtaken read's exception logs nothing; one failure logs once, three in a row still once, and reading again logs once; a read cancelled by `Dispose` logs nothing even when it throws a non-cancellation exception; `Restore(true)` then a good read logs reading again once; ticks during a slow read are skipped, asserted after `TicksHandled` shows they ran; after each re-read, good or failed, the after-re-read action runs; nothing runs after `Dispose`. Every existing `RepositoriesTests` and `ScanActivityTests` test passes unchanged |
| #149 | `QueryValuesTests`: `"3"` is 3, `"-3"`, `" 3"`, `"abc"` and null are none; `failed`, `Failed` and `FAILED` are Failed; `"1"` and `"Nope"` are ignored; duplicates come once, in the enum's order; `Names` of none is null. `FilterAddressTests`: A, B and C written and echoed in order are each an echo; an echo of A after B and C were written is an echo and forgets A only; an address never written is not an echo; writing the address the browser will end up at does not navigate, and writing back the starting address after another write does; the 21st write forgets the first. `ScanActivityTests`: three chips clicked with their echoes held back all stand, and the URL is the last one written (decision 11); every existing test passes unchanged |

By hand, in the Browser pane, after #149, against the local database: `/repositories` and `/scans` look and behave as before, including a re-read picking up a new run; on `/scans`, three chips clicked as fast as possible all stand and the address bar ends with all three; a filter set by a pasted link and by the nav item is still adopted. This is the check that the address the browser hands back is exactly the one written, which `FilterAddress` relies on and bUnit cannot show. What each showed goes in the pull request.

The 80% line coverage gate on `Dashboard` is run before the pull request is completed (RepoScanner ADR-029).

*After #149, 2026-10-15: the checks were run by hand in the Browser pane against SQL Server Express, Azurite and the scanner, with the dashboard on port 5197 from a separate build folder. At 1440 px `/scans` and `/repositories` drew as before, the twins still told apart as `Kudos Wall · a94e21f6` and `· 36c582af`. Scan now on `victim-repo` saved run 1002 as Completed in about 4 seconds, and within the next 10-second re-read, without a reload, both pages showed it: Repositories the row `just now` with Scan now enabled again, Scan activity going from 9 runs to 10 with the new one at the top (Running was not seen, as the scan finished inside one re-read). Three real clicks on Running, Failed and Completed left all three pressed, "10 of 10 scan runs" and `?status=Running&status=Completed&status=Failed`, and so did five runs of the three clicks fired in the same instant from script. The nav item cleared the filters, and `/scans?repo=1&status=Completed` pasted into a new tab opened as "5 of 10 scan runs" with Completed alone pressed. The dashboard logged no errors, its only warning being the https redirect port one that the http launch profile always gives. Not checked by hand: a link clicked while the page's own address updates are still on their way, which cannot be timed by hand; `FilterAddressTests` and `ScanActivityTests.Chips_ALinkArrivingBeforeTheirEchoes_EndsWhereTheBrowserIs` cover it.*

## Order of work

One task at a time, a commit each, whose message starts "This commit" and ends with its task number:

1. **#146** This design document, and the implementation plan.
2. **#147** The safety-net tests, on today's code.
3. **#148** `LiveReader<T>`, and both pages moved onto it.
4. **#149** `QueryValues` and `FilterAddress`, Scan activity moved onto them, Issue 4's known limitation, and the checks by hand.

## Not in Issue 4a

| Item | Where it is on the board |
|---|---|
| Hiding the previous filter's rows when a read fails just after a filter change (Issue 4's other known limitation) | Not planned; the error bar explains it and the next read fixes it |
| Moving persistence into the helper | Not planned (decision 4) |
| The Findings page and its filters | Issue 5 (#123), which uses these pieces |
| `StatusFooter` | Nothing to share (decision 14) |

## Known limitations

- After a link or Back used while the page's own address updates are still on their way, the page reads the filters of each update as it arrives, briefly, before settling where the browser ends.
