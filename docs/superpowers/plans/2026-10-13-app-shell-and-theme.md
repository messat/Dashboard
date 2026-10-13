# Issue 2: App shell and theme, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace Issue 1's default Fluent frame with the mockups' shell and Blacklight's light theme: a white header with the shield, name, centred logo and empty user slot; a nav listing only built pages, in Fluent's drawer at 1024 px or narrower; the repository count and queue in a footer strip; a `PageHeader` every page starts with; and the accent `#9D2F84` applied through Fluent's theme service.

**Architecture:** `MainLayout` arranges five small components in `FluentLayout`'s areas: `BrandTheme` (applies the theme on the first interactive render), `AppHeader`, `AppNav`, the page, and `StatusFooter`, which takes over Home's count read unchanged (streamed, persisted). The accent's hex lives only in `Theme/Brand.cs`; the app's own colours live only in `wwwroot/css/tokens.css`, and a test fails if any component holds a hex colour.

**Tech Stack:** As Issue 1, plus `Microsoft.FluentUI.AspNetCore.Components.Icons` 5.0.0.

**Spec:** [docs/design/2026-10-13-app-shell-and-theme.md](../../design/2026-10-13-app-shell-and-theme.md), committed as `1fb84aa` (#140). Read its Decisions, The theme, The footer and Testing before starting; this plan argues from it. The visual spec is `docs/design/mockups/Shell.dc.html` and `Tokens.dc.html`.

**Scope:** #141 (Task 1), #142 (Task 2), #143 (Task 3), #144 (Task 4), #139 (Task 5), #145 (Task 6). After Task 6, one fresh review of the whole branch, then superpowers:finishing-a-development-branch.

## Global Constraints

- Branch: `feature/140-app-shell-and-theme` (from `develop` at `459d433`, with the reference fixes `6b3498f` and the design `1fb84aa`).
- **Commits:** one per board task, message starting `This commit` and ending with the task number. Never mention Claude, Opus or any AI tool; no `Co-Authored-By`. Add files by name. The user asked for the Issue to be carried through without stopping between tasks; **stop before pushing or opening the pull request**.
- **Board:** each task to Doing when it starts and Done at its commit: `az boards work-item update --org https://dev.azure.com/Blacklight-Internal --id <id> --state <Doing|Done>`. #140 to Doing at Task 1.
- **Code conventions:** as Issue 1 (RepoScanner ADR-021): sealed or static classes, explicit types, block bodies, `using (...) { }`, no implicit usings, a comment giving the reason for each non-obvious line, citing the Issue 2 design by decision number. Tests: NUnit, `Method_Condition_Result`, `Assert.EnterMultipleScope()`, bUnit 2 through `FluentTestContext.Create()`.
- **Colour rule:** no hex colour in any `.razor` or `.razor.css` file under `src/Dashboard/Components/` (except the excluded template file `Layout/ReconnectModal.razor.css`). The accent's hex is only in `src/Dashboard/Theme/Brand.cs`; the app's other colours only in `src/Dashboard/wwwroot/css/tokens.css`. Neutrals, text, spacing and type use Fluent's tokens (`--colorNeutralBackground1`, `--colorNeutralBackground2`, `--colorNeutralBackground3`, `--colorNeutralBackground1Selected`, `--colorNeutralStroke2`, `--colorNeutralForeground3`, `--colorBrandForeground1`, `--spacing...`, `--fontSize...`).
- **Exact copy:**
  - Header: `Code Repo Analysis`; logo alt `Blacklight Software`; logo source `images/blacklight-logo.png`.
  - Footer: `Scan database: reading · Scan now sends to {queue}`; `Scan database: {n} repositories · Scan now sends to {queue}` (`1 repository`); `Scan database: can't be read right now · Scan now sends to {queue}`; Error log `Could not read the scan database for the footer`.
  - Theme Warning log: `Could not apply the Blacklight theme`.
  - Home: title `Home`, subtitle `How healthy your repositories are right now`, card `Open findings by severity, type and repository will show here.`
  - Tab title: `{Title} · Code Repo Analysis`.
- **Sizes:** header 48 px; nav 240 px; footer 32 px; page padding 24 px by 32 px; user slot 32 px; logo 30 px tall; shield icon 24 px; selected bar 3 px. `FluentLayout.MobileBreakdownWidth` = `1024`.
- No em dash (U+2014) in any file. British English.
- At the end of each task, `dotnet build Dashboard.sln` has zero warnings and `dotnet test Dashboard.sln` passes with the 80% line coverage gate. 93 tests pass before Task 1. Filtered runs add `-p:CollectCoverage=false`.

## Review Focus

Inputs the spec implies but no test names, most likely to bite first. Each has its test in the task named.

1. **One `<h1>` per page** (Tasks 3 and 6): `FocusOnNavigate` focuses the first `h1`, so the header must never use one and `PageHeader`'s must be the only one: `AppHeaderTests.Render_HasNoHeading` and `ProgramTests.RunAsync_WhenStarted_ServesExactlyOneHeading`.
2. **The logo and `tokens.css` are actually served** (Tasks 2 and 3): a file copied to the wrong folder renders a broken image or no colours with every component test still green: `ProgramTests.RunAsync_WhenStarted_ServesTheStylesheetAndTheLogo`, through the probe's extra paths.
3. **Prerendering never calls the theme** (Task 2): there is no browser during prerendering, so a call there would log the Warning on every page view: `ProgramTests.RunAsync_WhenStarted_DoesNotWarnAboutTheTheme`.
4. **A failing footer read leaves the page usable** (Task 5): the page is served, with the footer's failure text and the page's own content: `ProgramTests.RunAsync_WhenTheFooterCannotRead_StillServesThePage`.
5. **The drawer threshold is exactly 1024 px** (Task 3): decision 3 rests on one parameter: `MainLayoutTests.Render_SwitchesToTheDrawerAt1024Pixels`, reading `FluentLayout`'s `MobileBreakdownWidth`.

---

### Task 1: DASH-ADR-002 amended (#141)

**Files:** Modify `docs/adr/DASH-ADR-002-fluent-ui-blazor.md`.

**Interfaces:** Consumes the spec's decisions 1 to 5, 10, 13, 17 and 19. Produces the v5 names later tasks use.

- [ ] **Step 1:** Set #140 and #141 to Doing.
- [ ] **Step 2:** Append `## Amendments` with one entry, `**2026-10-13 (#141, Issue 2 design):**`, in RepoScanner ADR-008's amendment style, covering: the mockups name v4 components; in 5.0.0 the shell is `FluentLayout` with `FluentLayoutItem` areas, `FluentLayoutHamburger`, `FluentNav` and `FluentNavItem`, the spinner `FluentSpinner`, and the theme `IThemeService` with `ThemeSettings`, not `FluentDesignTheme`; light only, the accent `#9D2F84` exact; v5's drawer at 1024 px or narrower in place of the mockups' icon rail; the nav listing only built pages; Fluent's own focus ring kept; v5 has no breadcrumb, search box or charts, met by `FluentLink`, `FluentTextInput` and Blazor-ApexCharts (DASH-ADR-003, #135); the Icons package `Microsoft.FluentUI.AspNetCore.Components.Icons` 5.0.0; the mockups' PNG logo until an SVG. End: "The choice of Fluent UI Blazor is unchanged."
- [ ] **Step 3:** `python -c "import sys; print(open(sys.argv[1], encoding='utf-8').read().count(chr(0x2014)))" docs/adr/DASH-ADR-002-fluent-ui-blazor.md` (counts em dashes, U+2014) prints `0`.
- [ ] **Step 4:** Commit, `This commit amends DASH-ADR-002 for the mockups: ...` ending `#141`. #141 to Done.

---

### Task 2: Theme and tokens (#142)

**Files:**
- Create: `src/Dashboard/Theme/Brand.cs`, `src/Dashboard/Components/Layout/BrandTheme.razor`, `src/Dashboard/wwwroot/css/tokens.css`
- Modify: `src/Dashboard/Components/App.razor`, `src/Dashboard/Components/Layout/MainLayout.razor`, `tests/Dashboard.Tests/HomePageProbe.cs`, `Directory.Packages.props` and `tests/Dashboard.Tests/Dashboard.Tests.csproj` (+ `Microsoft.Extensions.Diagnostics.Testing` 10.10.0, the enqueuer's version, for `FakeLogger`)
- Create (test helpers): `tests/Dashboard.Tests/Components/FakeThemeService.cs`, `tests/Dashboard.Tests/RepositoryRoot.cs`
- Test: `tests/Dashboard.Tests/Components/BrandThemeTests.cs`, `tests/Dashboard.Tests/Theme/TokensTests.cs`, `tests/Dashboard.Tests/Theme/ThemeRulesTests.cs` (new); `tests/Dashboard.Tests/ProgramTests.cs` (modified)

**Interfaces:**
- Produces:
  - `Dashboard.Theme.Brand`, `public static class`: `public const string Accent = "#9D2F84";`.
  - `Dashboard.Components.Layout.BrandTheme`: a component with no markup that injects `IThemeService` and `ILogger<BrandTheme>`; in `OnAfterRenderAsync(bool firstRender)`, when `firstRender`, calls `SetThemeAsync(new ThemeSettings(Brand.Accent, 0, 0, ThemeMode.Light, true))`; any exception is logged once at Warning as `Could not apply the Blacklight theme` and swallowed. `MainLayout` renders `<BrandTheme />` first.
  - `tokens.css`: `:root { ... }` with exactly the spec's The theme table, eleven colour variables and their five `-text` partners.
  - Test helper `FakeThemeService : IThemeService`: records each `ThemeSettings` passed to `SetThemeAsync(ThemeSettings)` in `public List<ThemeSettings> Applied`; `public Exception? Fail { get; set; }` makes that call throw it; every other member throws `NotSupportedException`.
  - `HomePageProbe.Register(IServiceCollection services, ProbeResult result, params string[] alsoGet)`: after `/`, also GETs each path in `alsoGet` and stores its status in `ProbeResult.Statuses` (`Dictionary<string, HttpStatusCode>`).

- [ ] **Step 1:** Set #142 to Doing.
- [ ] **Step 2: Write the failing tests.**
  - `BrandThemeTests.Render_FirstTime_AppliesTheBrandInLightModeExactly`: with `FakeThemeService` registered as `IThemeService`, render `BrandTheme`; `Applied` has one item whose `Color` is `"#9D2F84"`, `Mode` `ThemeMode.Light`, `IsExact` `true`.
  - `BrandThemeTests.Render_Again_DoesNotApplyItAgain`: render, then `Render()` the same component again; `Applied` still has one item.
  - `BrandThemeTests.Render_WhenTheThemeServiceFails_LogsOneWarningAndCarriesOn`: `Fail = new InvalidOperationException("no browser")`, a `FakeLogger<BrandTheme>` (from `Microsoft.Extensions.Diagnostics.Testing`, added to the test project at the enqueuer's version 10.10.0); render does not throw; exactly one record, Warning, message `Could not apply the Blacklight theme`, with the exception.
  - `TokensTests.TokensCss_DefinesEachVariableWithTheTokenSheetsValue`: a `[TestCase]` per row of the spec's table (variable, value), reading `src/Dashboard/wwwroot/css/tokens.css` through a `RepositoryRoot` helper that walks up to `Dashboard.sln`, as the enqueuer's does; the file contains `{variable}: {value};`.
  - `ThemeRulesTests.Components_HoldNoHexColour`: every `*.razor` and `*.razor.css` under `src/Dashboard/Components/`, except `Layout/ReconnectModal.razor.css`, has no match for the colour-value pattern `:[^;{}]*#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{3,4})\b`, which catches `color: #9D2F84` and `style="background:#fff"` but not a selector such as `#blazor-error-ui`; the failure message lists each file and match. A second case, `ColourPattern_CatchesAValueButNotASelector`, pins the pattern itself on those three strings.
  - `ProgramTests.RunAsync_WhenStarted_ServesTheFluentHomePage` also asserts the body contains `css/tokens.css`. `ProgramTests.RunAsync_WhenStarted_DoesNotWarnAboutTheTheme`: the probe run's output has no line containing `Could not apply the Blacklight theme` (Review Focus 3). `ProgramTests.RunAsync_WhenStarted_ServesTheStylesheetAndTheLogo`: probe with `alsoGet` `/css/tokens.css`; its status is 200 (the logo path is added in Task 3; Review Focus 2).
- [ ] **Step 3:** Run `dotnet test Dashboard.sln -p:CollectCoverage=false`. Expected: FAIL to compile (no `Brand`, `BrandTheme`, `FakeThemeService` members), then, once they compile, the behaviour tests fail.
- [ ] **Step 4: Implement** the Interfaces block. `App.razor` links `css/tokens.css` straight after Fluent's stylesheet, by plain `href` as Fluent's is. If `ThemeRulesTests` finds a hex already in a non-template component (such as `MainLayout.razor.css`'s template rules), replace it with a Fluent token.
- [ ] **Step 5:** `dotnet build Dashboard.sln` then `dotnet test Dashboard.sln`. Expected: 0 warnings; all pass; coverage at least 80%.
- [ ] **Step 6:** Commit, `This commit applies Blacklight's theme: ...` ending `#142`. #142 to Done.

---

### Task 3: Header (#143)

**Files:**
- Modify: `Directory.Packages.props`, `src/Dashboard/Dashboard.csproj`, `src/Dashboard/Components/_Imports.razor`, `src/Dashboard/Components/Layout/MainLayout.razor`, `MainLayout.razor.css`
- Create: `src/Dashboard/Components/Layout/AppHeader.razor`, `AppHeader.razor.css`; `src/Dashboard/wwwroot/images/blacklight-logo.png` (copied from `docs/design/mockups/`)
- Test: `tests/Dashboard.Tests/Components/AppHeaderTests.cs` (new); `MainLayoutTests.cs`, `ProgramTests.cs` (modified)

**Interfaces:**
- Consumes: `Brand` and the layout from Task 2.
- Produces: `AppHeader` (no parameters), rendered in `FluentLayoutItem Area="LayoutArea.Header"`; `FluentLayout` with `MobileBreakdownWidth="1024"`; `_Imports.razor` gains `@using Icons = Microsoft.FluentUI.AspNetCore.Components.Icons`.

- [ ] **Step 1:** Set #143 to Doing. Add `Microsoft.FluentUI.AspNetCore.Components.Icons` 5.0.0 to `Directory.Packages.props` (comment: Fluent's icons, Issue 2 design decision 17) and `Dashboard.csproj`. Build and run the vulnerability check as Issue 1 did: 0 warnings, none vulnerable.
- [ ] **Step 2: Write the failing tests.**
  - `AppHeaderTests.Render_LinksTheShieldAndTheNameHome`: one `a[href='/']` whose text is `Code Repo Analysis` and which contains the shield icon's `svg`.
  - `AppHeaderTests.Render_ShowsTheLogoAsALinkHome`: an `img` with `src` `images/blacklight-logo.png` and `alt` `Blacklight Software`, inside an `a[href='/']`.
  - `AppHeaderTests.Render_KeepsAnEmptyUserSlotHiddenFromScreenReaders`: an element with class `user-slot`, `aria-hidden="true"`, no children.
  - `AppHeaderTests.Render_HasNoHeading`: no `h1` to `h6` (Review Focus 1).
  - `MainLayoutTests.Render_ShowsTheHeaderAndTheHomeLink` changes to find the nav's link inside `FluentNav`'s markup, since the header now holds links to `/` too; it also asserts the header's `Code Repo Analysis`. `MainLayoutTests.Render_SwitchesToTheDrawerAt1024Pixels`: `FindComponent<FluentLayout>().Instance.MobileBreakdownWidth` is `1024` (Review Focus 5).
  - `ProgramTests.RunAsync_WhenStarted_ServesTheStylesheetAndTheLogo` adds `/images/blacklight-logo.png`, status 200.
- [ ] **Step 3:** Run them: FAIL (no `AppHeader`).
- [ ] **Step 4: Implement** `AppHeader`: `FluentLayoutHamburger` first (its default shows it only in the mobile layout), then the link with `FluentIcon` of `Icons.Filled.Size24.Shield` coloured by `--colorBrandForeground1` and the name; the logo link centred by absolute positioning in the 48 px header; the empty user slot on the right. Styles from the spec's decision 12, Fluent tokens only. In `MainLayout`, replace Issue 1's title `div` with `<AppHeader />` and set `MobileBreakdownWidth="1024"`. Remove `.app-title` from `MainLayout.razor.css`.
- [ ] **Step 5:** Build and test: 0 warnings; all pass; coverage at least 80%.
- [ ] **Step 6:** Commit, `This commit adds the header: ...` ending `#143`. #143 to Done.

---

### Task 4: Navigation (#144)

**Files:** Create `src/Dashboard/Components/Layout/AppNav.razor`, `AppNav.razor.css`; modify `MainLayout.razor`; test `tests/Dashboard.Tests/Components/AppNavTests.cs` (new), `MainLayoutTests.cs`.

**Interfaces:** Produces `AppNav` (no parameters), rendered in `FluentLayoutItem Area="LayoutArea.Navigation" Width="240px"`. Later Issues add one `FluentNavItem` each here.

- [ ] **Step 1:** Set #144 to Doing.
- [ ] **Step 2: Write the failing tests.**
  - `AppNavTests.Render_ListsOnlyHome`: exactly one `a` element; its `href` is `/` and its text `Home`.
  - `AppNavTests.Render_OnTheHomePage_MarksHomeActive`: with bUnit's `NavigationManager` at `/`, the `FluentNavItem` instance's `Active` is `true`.
- [ ] **Step 3:** Run: FAIL.
- [ ] **Step 4: Implement** `AppNav`: `FluentNav` with one `FluentNavItem Href="/" Match="NavLinkMatch.All"`, `IconRest` `Icons.Regular.Size20.Home`, `IconActive` `Icons.Filled.Size20.Home`, text `Home`. Selected style from decision 13 with Fluent tokens. `MainLayout` renders `<AppNav />` in the Navigation area in place of Issue 1's inline `FluentNav`.
- [ ] **Step 5:** Build and test as before.
- [ ] **Step 6:** Commit, `This commit adds the navigation: ...` ending `#144`. #144 to Done.

---

### Task 5: Footer status strip (#139)

**Files:**
- Create: `src/Dashboard/Components/Layout/StatusFooter.razor`, `StatusFooter.razor.css`
- Modify: `MainLayout.razor`, `src/Dashboard/Components/Pages/Home.razor`
- Test: `tests/Dashboard.Tests/Components/StatusFooterTests.cs` (new, from `HomeTests`); `HomeTests.cs`, `ProgramTests.cs` (modified)

**Interfaces:**
- Consumes: `IRepositoryQueries`, `QueueOptions` (Issue 1).
- Produces: `StatusFooter` (no parameters), `[StreamRendering]`, in `FluentLayoutItem Area="LayoutArea.Footer"`; `internal const string PersistedStateKey = "Dashboard.StatusFooter.ScanDatabase"`; `public sealed record PersistedState(int? RepositoryCount, bool ReadFailed)`. Home's own copies of these, and its injections of `IRepositoryQueries`, `IOptions<QueueOptions>`, `ILogger<Home>` and `PersistentComponentState`, are removed.

- [ ] **Step 1:** Set #139 to Doing.
- [ ] **Step 2: Write the failing tests.** Move every count test from `HomeTests` to `StatusFooterTests`, rendering `StatusFooter` with the same `FakeRepositoryQueries`, queue `scan-ondemand` and persisted-state helpers, and with the footer's copy from Global Constraints: reading, `7 repositories`, `1 repository`, `0 repositories`, the failure text and its one Error record (`FakeLogger<StatusFooter>`), a reload reading again, a persisted count and a persisted failure used without reading, an unfinished persisted read read again, and the count saved when persisting. `HomeTests` keeps only `Render_ShowsTheHeading` and gains `Render_ReadsNothing`, asserting the fake's `Calls` is 0.
  - `ProgramTests.RunAsync_WhenStarted_ServesTheFluentHomePage` asserts `Scan database: 7 repositories · Scan now sends to scan-test` in place of `Scan database: 7 repositories`. `RunAsync_WhenTheReadIsSlow_StreamsTheSpinnerThenTheCount` becomes `..._StreamsReadingThenTheCount`: `Scan database: reading` before `Scan database: 7 repositories`. `RunAsync_WhenTheFooterCannotRead_StillServesThePage`: queries throwing; status 200, `Scan database: can't be read right now`, and `Home` in the body (Review Focus 4).
- [ ] **Step 3:** Run: FAIL.
- [ ] **Step 4: Implement** `StatusFooter` from Home's current read, persistence and logging, with the footer's copy and decision 14's style. `MainLayoutTests` now registers a `FakeRepositoryQueries` and `QueueOptions`, since the layout renders the footer. If `[StreamRendering]` on a layout component does not stream (the slow-read test shows no `Scan database: reading`), record a ruling and move the attribute to where it streams; the test is the judge.
- [ ] **Step 5:** Build and test as before.
- [ ] **Step 6:** Commit, `This commit adds the footer status strip: ...` ending `#139`. #139 to Done.

---

### Task 6: Page pattern and home placeholder (#145)

**Files:**
- Create: `src/Dashboard/Components/Shared/PageHeader.razor`, `PageHeader.razor.css`
- Modify: `src/Dashboard/Components/_Imports.razor`, `src/Dashboard/Components/Pages/Home.razor`, `MainLayout.razor.css`, `README.md`
- Test: `tests/Dashboard.Tests/Components/PageHeaderTests.cs` (new); `HomeTests.cs`, `ProgramTests.cs` (modified)

**Interfaces:** Produces `Dashboard.Components.Shared.PageHeader`: `[Parameter, EditorRequired] public string Title { get; set; } = string.Empty`, `[Parameter] public string? Subtitle`, `[Parameter] public RenderFragment? Filters`, `[Parameter] public RenderFragment? PrimaryAction`. `_Imports.razor` gains `@using Dashboard.Components.Shared`.

- [ ] **Step 1:** Set #145 to Doing.
- [ ] **Step 2: Write the failing tests.**
  - `PageHeaderTests.Render_ShowsTheTitleAsTheHeadingAndTheSubtitle`; `Render_WithoutFiltersOrAnAction_HasNoToolbar` (no `.toolbar`); `Render_WithFiltersAndAnAction_PutsFiltersLeftAndTheActionRight` (`.toolbar-filters` holds the filters fragment, `.toolbar-action` the action); `Render_SetsTheTabTitle` (the `PageTitle` component's content is `Home · Code Repo Analysis`, through bUnit's `FindComponent<PageTitle>`).
  - `HomeTests.Render_ShowsTheHeaderAndThePlaceholder`: the `h1` `Home`, the subtitle and the card's text.
  - `ProgramTests.RunAsync_WhenStarted_ServesExactlyOneHeading`: the served body has exactly one `<h1` (Review Focus 1).
- [ ] **Step 3:** Run: FAIL.
- [ ] **Step 4: Implement** `PageHeader` (decision 15) and Home (decision 16, the card a `FluentCard`). `MainLayout.razor.css`'s `.page` gets the grey ground `--colorNeutralBackground2` and padding `var(--spacingVerticalXXL) var(--spacingHorizontalXXXL)` (24 by 32 px).
- [ ] **Step 5:** Build and test as before.
- [ ] **Step 6: By hand.** Run the app against the local database and open it in the Browser pane: at 1440 by 900 against `docs/design/mockups/Shell.dc.html`; at 1024 by 768, the nav in the drawer and the hamburger opening it; with the pane's colour scheme dark, still light; reload, and the accent is there from the first paint. Note each result for the pull request, and update the spec's The theme section with what the reload showed.
- [ ] **Step 7: README.** In "What it is", describe the shell; add "Theme and colours": light only, the accent in `Theme/Brand.cs`, the other colours in `wwwroot/css/tokens.css`, and the rule its test enforces.
- [ ] **Step 8:** Commit, `This commit adds the page pattern and the home placeholder: ...` ending `#145`. #145 to Done.
