# Dashboard mockups

Design handback for the Code Repo Analysis dashboard, exported from the Claude Design canvas on 12 Oct 2026. Read this with `../design-context.md`, which is the brief these screens answer.

## What is here

| File | What it is |
|---|---|
| `canvas.json` | The index. `boards` lists every artboard with its frame size; `notes` holds the sticky notes, one per screen, naming the Fluent UI Blazor component for each element. Read the notes first. |
| `Tokens.dc.html` | Token sheet: accent, neutrals, severity, status and finding-type colours with their hex values and Fluent token names, type scale, spacing, sizes. |
| `Components.dc.html` | The component map: every element on every screen and the Fluent component that builds it. This is the authoritative list. |
| `ChartSpec.dc.html` | How the two Home charts are drawn: colours, order, gaps, tooltip, click targets, empty states, and the queries behind them. |
| `Shell.dc.html` | The app shell, annotated: header, hamburger, logo, nav, body pattern, footer strip. |
| `Main.dc.html` | Home `/`, populated. Stat cards, stacked bar per repository, donut by type, Needs attention list. |
| `HomeLoading.dc.html`, `HomeEmpty.dc.html` | Home states. |
| `Repositories.dc.html` | `/repositories`, populated, with the Scan now toast and a Running row. |
| `RepositoriesSendFailed.dc.html` | Scan now send failure message bar. |
| `RepositoriesLoading.dc.html`, `RepositoriesEmpty.dc.html`, `RepositoriesError.dc.html` | Repositories states. `RepositoriesError` is the one error example; every page's error state looks like it. |
| `Findings.dc.html` | `/findings`, populated, 25 open findings in the default sort. |
| `FindingsLoading.dc.html`, `FindingsEmptyFiltered.dc.html`, `FindingsEmpty.dc.html` | Findings states. |
| `FindingDetail.dc.html` | `/findings/{id}`, an Open package finding (Newtonsoft.Json 12.0.1). |
| `FindingDetailSuppressed.dc.html` | The same page for a Suppressed secret finding, with the masked preview and the "by [user]" placeholder. |
| `FindingDetailLoading.dc.html`, `FindingDetailNotFound.dc.html` | Finding detail states. |
| `ScanActivity.dc.html` | `/scans`, populated. |
| `ScanActivityLoading.dc.html`, `ScanActivityEmpty.dc.html` | Scan activity states. |
| `MarkFalsePositive.dc.html` | The dialog over the finding detail page, plus the after-confirm toast. |
| `blacklight-logo.png` | The header logo. The HTML references it as `blacklight-logo.png`. It is a 195×61 PNG; ask for the SVG before shipping. |

## How to read the HTML

The `.dc.html` files are mockup source, not markup to copy into Razor.

- Ignore the scaffolding: `<x-dc>`, `<helmet>`, `<script src="./support.js">`, the `data-props` block and the `class Component extends DCLogic` script. They belong to the canvas, not the design.
- `{{accent}}` means the brand accent `#9D2F84`, which in the app is `FluentDesignTheme` `CustomColor`.
- Everything else is the spec: the layout, the px sizes, the hex values, the copy, the sample data, the `aria-*` attributes.
- Build with Fluent UI Blazor v5 components, named in `Components.dc.html` and in the `canvas.json` notes. Do not reproduce the inline CSS. Where the mockup draws a control by hand (a toggle chip, a segmented control, a tooltip), the note says which Fluent component to use.
- The component names are the v4 names. Check the v5 docs and migration guide, and record any rename in DASH-ADR-002.
- Colours never carry meaning alone: every badge has its label, every chart has a legend.

## Build order

As the brief says: Repositories and Scan now → Scan activity → Findings → Finding detail and the dialog → Home last, because it needs the findings queries.

## Decisions made on the canvas that the brief left open

- The header is neutral white, not Fluent's default accent fill. The accent is kept for the one primary action per view, the selected nav link, links and focus rings.
- Severity hexes are tuned rather than Fluent's defaults: Critical `#962040`, High `#C74E0A`, Medium `#EAA300` (dark text), Low `#4A6B80`. Fluent's red and dark orange sit too close as adjacent bar segments, and white text on `#DA3B01` fails AA at 12 px. These pass both. Nearest Fluent ramps are named on the token sheet.
- Finding-type colours, used only in the donut: Secret `#A86B00`, Package `#3B5BDB`, Code pattern `#0E8A6C`.
- Scan now is an outline button per row, not accent; seven accent buttons on one page would break the one-primary-per-view rule.
- Home has no toolbar: it has no filters and no primary action.
- The nav collapses to a 48 px icon rail from the hamburger. The collapsed state is described, not drawn.
