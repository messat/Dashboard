# Architecture Decision Records

Each file records one decision: the context that forced it, what was decided, and what follows from it.

This repository's decisions are numbered DASH-ADR-001 onwards, so they never clash with RepoScanner's ADR numbers. A RepoScanner decision is cited as "RepoScanner ADR-014". RepoScanner's ADR-001 to ADR-019 describe the whole system, the dashboard included, and still apply here: see [RepoScanner's ADR index](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/README.md&version=GBdevelop). The next new ADR is **DASH-ADR-005**.

| ADR | Decision | Status |
|---|---|---|
| [DASH-ADR-001](DASH-ADR-001-own-repository-and-own-copy-of-the-data-model.md) | The dashboard has its own repository and its own copy of the data model | Accepted |
| [DASH-ADR-002](DASH-ADR-002-fluent-ui-blazor.md) | Fluent UI Blazor for the dashboard's components | Accepted |
| [DASH-ADR-003](DASH-ADR-003-home-charts-drawn-in-razor.md) | Home's charts are drawn in Razor, with no chart library | Accepted |
| [DASH-ADR-004](DASH-ADR-004-triage-in-the-dashboard.md) | Triage in the dashboard: whose name is recorded, no second approver, and a conditional write | Accepted |

## Writing a new ADR

Copy the layout of an existing file: a title `# DASH-ADR-NNN: <decision>`, the status, date and source, then `## Context`, `## Decision` and `## Consequences`. A decision is never edited to mean something else: it is amended with a dated note, or superseded by a new ADR that says which one it replaces. An ADR is added in the same pull request as the change it explains.
