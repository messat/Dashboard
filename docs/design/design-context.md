# Code Repo Analysis Dashboard - UI Design Context

## What this is

An internal security dashboard for Blacklight Software developers. RepoScanner clones Blacklight's Azure DevOps repositories nightly and on demand, and writes findings to a SQL database. The dashboard reads that database and is where developers triage: sort by severity, mark false positives, track fixes, and request a scan now.

- Three finding types: hard-coded secrets, vulnerable NuGet packages, insecure code patterns (Roslyn)
- Stack: Blazor Web App on .NET 10, Interactive Server render mode, Fluent UI Blazor 5.0.0 (`Microsoft.FluentUI.AspNetCore.Components`), EF Core reading RepoScanner's schema, Serilog, NUnit + bUnit
- Users: 5 to 10 Blacklight developers, a technical manager and a DevOps specialist. All live in Azure DevOps and Microsoft 365 every day, so Fluent is familiar
- Desktop browser, internal only. No sign-in in this release; Entra ID through App Service Easy Auth later
- This is also Muhammad's Level 4 EPA project, so every design choice needs a reason he can defend, and the app is meant to replace SonarQube for Blacklight over time

## Jobs the UI must do

A developer opens the dashboard to answer five questions, in this order of frequency:

1. How healthy are our repos right now? Open findings by severity, by type and per repository, and when each repo was last scanned.
2. What is behind that number? Drill from a chart segment, a stat card or a repository row into the findings it counts.
3. Is this finding real, and what do I do about it? Read what and where, then mark it a false positive with a reason (and an optional until date), mark it resolved, or reopen it.
4. Scan this repo now. One click per repository, then see the latest scan status: Running, Completed, PartiallyCompleted or Failed.
5. Can I trust this? Scan age, failed scans and stale repos must be visible without digging.

## Visual direction

Fluent bones with Blacklight's accent: it should look like a sibling of Azure DevOps and model-driven Power Apps, not a marketing site.

- Fluent UI Blazor v5 components and design tokens only. No bespoke CSS framework, no Bootstrap
- Accent: Blacklight's brand colour `#9D2F84`, set once through `FluentDesignTheme` (CustomColor). Used for primary buttons, selected nav item, links and focus rings. One primary action per view
- Neutrals from Fluent's neutral palette. Light theme only; dark mode is not a requirement and is not built. Still no hard-coded hex in any component, Fluent tokens throughout
- Typography: Fluent defaults (Segoe UI stack). Page title, one-line subtitle, body, mono for file paths and package versions
- Density: a data tool. Grid rows about 36 px, compact padding, like Azure DevOps boards and queries
- Colour carries meaning only in badges and chips, with a text label always beside it. Never tint a whole table row

| Thing | Values | Colour and treatment |
| --- | --- | --- |
| Severity | Critical, High, Medium, Low | Red, orange, amber with dark text, blue-grey. Filled badge, label always shown |
| Finding type | Secret, Package, Code pattern | Fluent icons: Key, Box, Code. Icon plus label in grids, icon only in tight chips |
| Finding status | Open, Suppressed, Resolved | Neutral outline, neutral filled plus "until <date>", green |
| Scan run status | Running, Completed, PartiallyCompleted, Failed | Accent with spinner, green, amber, red |

## App shell and navigation

Header across the top, collapsible nav down the left, content in the body. Designed at 1440 wide, must hold at 1024, mobile out of scope.

- Header: app name "Code Repo Analysis" on the left. The right side is reserved for the signed-in user (Entra avatar) later; leave the slot, show nothing now
- Left nav: Home (`/`), Repositories (`/repositories`), Findings (`/findings`), Scan activity (`/scans`)
- Footer status strip, muted: "Scan database: 7 repositories · Scan now sends to scan-ondemand". Developer-facing, never the main message of a page
- Every page follows one pattern: page title, one-line subtitle, toolbar (filters and search on the left, primary action on the right), content, then the page's states
- Finding detail is its own page with a breadcrumb back to Findings, so a finding can be linked and shared
- Drill-down chain: Home chart segment or stat card → Findings pre-filtered → Finding detail page. Repositories row → Findings filtered to that repo

## Screens

Five screens and one dialog. Every data view has a loading state (progress ring), an empty state that says what happens next, and an error state (Fluent message bar: "Can't read the scan database right now. The error is in the log.").

### Home (`/`)

Health at a glance, every element an entry point into Findings.

- Stat cards, one row: Open findings, Critical, High, Repositories scanned, Last scan (relative time). Each card clicks through to the matching Findings filter
- Main chart: open findings per repository. Horizontal stacked bar, one bar per repo, segments by severity, sorted by Critical count descending. Clicking a segment opens `/findings?repo=X&severity=Y`
- Side chart: open findings by type (Secrets, Packages, Code patterns). Clicking a slice filters Findings by type
- Needs attention list: repos whose last scan Failed, repos not scanned in 7 or more days, repos with any Critical. One line each, linking to the repo's findings
- Not in this release: a 30-day trend line. The schema keeps no history to draw it from yet
- Empty: "Scan database: 0 repositories. The scanner adds a repository the first time it scans it."

### Repositories (`/repositories`)

One sortable grid with a search box, plus Scan now.

- Columns: Repository (name, project name underneath, Azure DevOps ID in a tooltip because two repos can share a name), Default branch, Last scan (status badge plus relative time, absolute UTC on hover), Open findings (severity chips: 2 Critical · 5 High · 1 Medium), Scan now (button)
- Scan now: click sends the request, toast "Scan requested for <name>. Results appear after the next run." Button reads Running and is disabled while the latest scan run is Running. Send failure shows an inline message bar: "Couldn't send the scan request. The error is in the log."
- Row click opens Findings filtered to that repository

### Findings (`/findings`)

The triage grid. Filters live in the URL so every chart link deep-links.

- Toolbar: Repository select, Severity multi-select chips, Type multi-select, Status segmented control (Open by default, Suppressed, Resolved, All), search over file path and rule name, Clear filters
- Count line under the toolbar: "42 findings, filtered from 180"
- Columns: Severity badge, Finding (rule name with type icon), Repository, Location (path:line in mono, truncated from the left so the file name survives), First seen, Last seen, Status, Mark false positive (button on every row)
- Default sort: Severity descending, then Last seen descending. Critical first, Low last
- Row click opens the finding's page. The row button lets a developer clear an obvious false positive without opening it
- Not in this release: multi-select and bulk actions. The row button covers the common case
- Empty with filters: "No findings match these filters" with a Clear filters link. Empty without: "No open findings"

### Finding detail (`/findings/{id}`)

Everything needed to decide, then one primary action.

- Header: severity badge, rule name, type icon, status chip, breadcrumb back to Findings
- Where: repository, branch, file path (copyable), line number
- What: rule description, why it matters, how to fix
- Evidence by type. Secret: masked preview only, for example `sk_live_****3f9a`, never the raw value. Package: package name, version found, fixed-in version, advisory link. Code pattern: the offending lines
- History: finding events newest first. Found 24 Sep · Re-found 11 Oct · Marked false positive by <user> 12 Oct, "test fixture", until 12 Nov · Resolved
- Actions. Open: Mark false positive (primary), Mark resolved. Suppressed or Resolved: Reopen
- The "by <user>" slot is a placeholder until sign-in exists; design it, do not hide it

### Scan activity (`/scans`)

A job history log, so a developer can see the scanner is alive and which runs failed.

- One grid over scan runs, newest first: Repository (name, project underneath), Started (relative, absolute UTC on hover), Status badge (Running, Completed, PartiallyCompleted, Failed), Duration once an end time is mapped
- Toolbar: Repository select, Status multi-select chips
- Row click opens Findings filtered to that repository
- Failed runs stand out: red badge, and the same rows feed the Needs attention list on Home
- Empty: "No scans yet. The nightly job adds a row the first time it runs."

### Mark false positive (dialog)

- Reason: required text area, short placeholder such as "Why is this not a real finding?"
- Suppress until: optional date picker. Blank means indefinitely
- Confirm (primary), Cancel. On confirm the status chip updates in place and a toast confirms with an Undo

## Fluent UI Blazor component map

Names below are the v4 names. v5.0.0 shipped on 25 September 2026 and may have renamed some, so Claude Code checks the v5 docs and migration guide before building, and DASH-ADR-002 records any swap.

| Need | Component |
| --- | --- |
| Shell | `FluentLayout`, `FluentHeader`, `FluentNavMenu` + `FluentNavLink`, `FluentBodyContent` |
| Grids | `FluentDataGrid` with `PropertyColumn` and `TemplateColumn`, sortable, paginated past 50 rows |
| Severity, status, type chips | `FluentBadge` with `Appearance`; `FluentIcon` for type |
| Stat cards | `FluentCard` |
| Loading | `FluentProgressRing` for pages, `FluentSkeleton` inside grids |
| Errors | `FluentMessageBar`, intent Error, not dismissible |
| Filters | `FluentSelect`, `FluentCombobox` (multi), `FluentSearch`, `FluentDatePicker` |
| Segmented status control | `FluentToggle` group or `FluentTabs`, whichever v5 styles cleaner |
| Dialogs | `FluentDialog` through `IDialogService` |
| Toasts | `FluentToast` through `IToastService` |
| Text input | `FluentTextArea`, `FluentTextField` |
| Tooltips | `FluentTooltip` |
| Charts | Fluent UI Blazor v5 ships its own charts (donut, bar and more under Charts on fluentui-blazor.net). Use those first; fall back to Blazor-ApexCharts only if Fluent has no horizontal stacked bar. Record the choice in DASH-ADR-003 |

Charts are styled to match Fluent whatever the library: flat fills, severity colours as above, legend as chips, no 3D, no gradients, one hover tooltip, click targets on every segment.

## Rules every screen follows

- Three states on every data view: loading, empty, error. Empty states say what happens next. Error copy follows the pattern "Can't <do the thing> right now. The error is in the log." The SignalR circuit is never lost on an error
- Times are stored in UTC. Show relative ("3 h ago") with the absolute UTC time in a tooltip
- Colour never carries meaning alone. Every badge has a text label; Medium's amber needs dark text for WCAG AA
- One primary action per view, in the accent colour. Everything else is neutral or outline
- Filters and selected finding live in the URL, so every chart segment and card is a link someone can share
- Never show a raw secret value, not in a grid, a panel, a tooltip or a toast. Masked preview and hash only
- Grids are keyboard-sortable, rows focusable, dialogs close on Escape
- Plain English. "Mark false positive", not "Suppress". "Finding", not "issue" or "vulnerability". "Scan now", not "Trigger scan"
- Desktop first. Nothing breaks at 1024 wide; mobile is out of scope

## Constraints Claude Code must respect

The design is built one Issue at a time on the existing skeleton, read-only until the suppression Issue.

- Blazor Web App, Interactive Server at the top level: every page runs on the server over one SignalR circuit per user. No JS interop beyond what Fluent itself needs. Charts come from Fluent UI Blazor's own chart components; Blazor-ApexCharts only as a fallback recorded in DASH-ADR-003
- Pages read only through query interfaces (`IRepositoryQueries` now, `IFindingQueries` and `IScanRunQueries` to come), each backed by `IDbContextFactory<DashboardDbContext>`, one context per call, `AsNoTracking`. Pages depend on the interfaces so bUnit can fake them
- Issues 1 and 2 write nothing to the database. Scan now sends to the `scan-ondemand` queue through `QueueClients`; the queue is not checked at start-up, so a missing queue surfaces on the first send
- Mark false positive and Mark resolved write `Findings` (`Status`, `SuppressedUntilUtc`, `SuppressedBy`, `SuppressionReason`, `ResolvedUtc`) and add `FindingEvents` rows. All columns already exist; no migration from the dashboard, ever
- No sign-in in this release. Build the user slot as a placeholder; do not build auth
- Every page state (loading, read, empty, error) has a bUnit test. The 80 percent line coverage gate runs before each pull request
- Build order: Repositories page and Scan now (Issue 2) → Scan activity (one grid over ScanRuns, already mapped) → Findings grid → Finding detail and the false positive dialog → Home stat cards and charts last, because they need the findings queries
- Fluent design tokens only; no Bootstrap, no hard-coded colours

## What Claude Design should hand back

A set Claude Code can build from without guessing: screens, states, component names and tokens.

- The shell plus five screens (Home, Repositories, Findings, Finding detail page, Scan activity) and the Mark false positive dialog, at 1440 wide, light theme only
- Each screen in its populated, loading and empty states, plus one error example
- Annotations naming the Fluent component for every element, using the map above
- A token sheet: accent, the four severity colours, the status colours, spacing scale, grid row height, type scale
- A chart style spec: severity colour per segment, legend, hover tooltip, click target, empty chart state
- Realistic sample data, not lorem ipsum: 7 repositories (two named `victim-repo` in different projects), and findings from Victim.App such as Newtonsoft.Json 12.0.1, SQL string concatenation, an empty catch, and a planted secret in `appsettings.json`
