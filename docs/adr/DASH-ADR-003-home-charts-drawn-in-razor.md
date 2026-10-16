# DASH-ADR-003: Home's charts are drawn in Razor, with no chart library

- **Status:** Accepted
- **Date:** 2026-10-16
- **Decided by:** Muhammad
- **Source:** Issue 6 design (`docs/design/2026-10-16-home.md`), decisions 1 and 2; task #135

## Context

Issue 6 (#132) gives Home two charts: a horizontal stacked bar of open findings per repository, split by severity, and a donut of open findings by type. The chart style spec (`docs/design/mockups/ChartSpec.dc.html`) asks for more than a picture. Every bar segment is a link to the findings it counts. Each row's label is two lines, the repository's name and its project, and is a link too. A repository with nothing open keeps its row, saying "No open findings". Tab reaches every segment, and Enter follows its link. The colours are the token sheet's severity and type colours, never repainted.

The brief allows "no JS interop beyond what Fluent itself needs" (`docs/design/design-context.md`). It named Fluent UI Blazor's own charts first and Blazor-ApexCharts as the fallback, recorded here. Fluent UI Blazor 5.0.0 has no chart components (DASH-ADR-002, 2026-10-13 amendment). On 2026-10-12, #135 chose Blazor-ApexCharts 7.0.0 for both charts.

## Decision

**Home's charts are drawn by the dashboard itself, in Razor, with no chart library.** The bar chart is HTML: a row per repository whose segments are links, each as wide as its share of the largest repository's total. The donut is an inline SVG ring whose slices are arcs. Both take their colours from `tokens.css` through CSS, so no component holds a hex colour.

Four ways were weighed:

- **Fluent UI Blazor's own charts.** There are none in 5.0.0.
- **Blazor-ApexCharts 7.0.0**, #135's choice. It draws through JavaScript in the browser, so its charts appear only once the circuit connects, after a skeleton. Its row labels are text, not links, and its segments answer a click with an event sent back to the server rather than being links in the Tab order. A repository with nothing open would be an empty bar. Each of these would be work against the library, and its JavaScript is beyond what the brief allows.
- **Another component library's charts.** They would bring a second look and theme beside Fluent's (DASH-ADR-002).
- **Drawing them in Razor.** Chosen.

## Consequences

No package is added, so there is nothing more to keep up to date. The charts are part of the page's own markup: they prerender with it, every segment is a real link that can be middle-clicked, copied or followed from the keyboard, and bUnit tests check each link and each width without a browser.

The dashboard owns about two small components and the arithmetic behind them: widths, arcs, minimum sizes and gaps. They have no axes, scales, gridlines or animation, none of which the spec asks for. A chart that needs them, such as the 30-day trend the brief leaves out of this release, reopens the question, and this ADR is then amended with a dated note, or a new ADR says it replaces this one.
