# DASH-ADR-001: The dashboard has its own repository and its own copy of the data model

- **Status:** Accepted
- **Date:** 2026-10-11
- **Source:** Agreed 2026-10-02 for dashboard Issue 1 (#92); repository created 2026-10-11 and decisions settled in the design discussion, task #93. The design is `docs/design/2026-10-11-solution-skeleton-and-host.md`

## Context

The dashboard is the Blazor Server app where people see what the scanner found and ask for a scan (epic #85). It runs as `id-dashboard` on App Service Linux B1 once deployed ([RepoScanner ADR-003](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-003-app-service-linux-for-the-blazor-dashboard.md&version=GBdevelop)), holds no Key Vault role and can only send to `scan-ondemand` ([RepoScanner ADR-014](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-014-two-runtime-identities.md&version=GBdevelop)).

It reads the scan database RepoScanner writes, and later writes to it to suppress and resolve findings. RepoScanner owns that database: its `RepoScanner.Data` library holds the EF Core model and the migrations, which RepoScanner applies ([RepoScanner ADR-006](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-006-migrations-applied-by-the-pipeline.md&version=GBdevelop)). The dashboard never creates or changes a table, and its identity cannot ([RepoScanner ADR-008](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-008-two-privilege-levels.md&version=GBdevelop)).

[RepoScanner ADR-029](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-029-this-release-runs-locally-without-pipelines.md&version=GBdevelop) keeps the dashboard in its own repository, runs this release locally only, with no pipeline and no Azure resource, and leaves how the repository is set up to this decision. App Service's Easy Auth, the sign-in the board planned (#97), exists only on App Service.

## Decision

**Its own repository.** The dashboard's code, tests and history live in the `Dashboard` repository in the Lumina project, not in RepoScanner. `main` and `develop` both start at a one-line README, and `develop` is the default branch. A change to the dashboard is reviewed, merged and released without touching the scanner or the enqueuer.

**Its own copy of the data model.** The dashboard keeps its own `DashboardDbContext` and entity classes, mapping only the tables and columns it reads: `Repositories` and `ScanRuns` to begin with, and more as a feature needs them. It has no migrations folder and never calls `Migrate` or `EnsureCreated`. It does not reference `RepoScanner.Data`: a NuGet package would need a feed and a pipeline to publish it, which this release does not have (RepoScanner ADR-029), and a project reference would tie the dashboard's build to a RepoScanner clone beside it. RepoScanner [ADR-010](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-010-deliberate-rejection-of-complexity.md&version=GBdevelop) rejects that kind of complexity.

**Kept in step by a start-up check.** At start-up the dashboard reads the newest migration in `__EFMigrationsHistory` and compares it with `ScanDatabaseSchema.ExpectedMigration`, the migration its copy was written against. If they differ, if no migration is applied, or if the database cannot be reached, it logs one line saying what to do and stops with exit code 1. `db_datareader` is enough to read the table, so the check needs no more rights than ADR-008 gives `id-dashboard`.

**No sign-in while it runs locally.** In this release the dashboard runs only on this machine, and nothing in Scan now needs to know who the user is. Once it is deployed, sign-in is Entra through App Service Easy Auth (RepoScanner ADR-003), and who may sign in, the whole tenant or one group, is decided then, with #97. Suppression will need the user's name for `SuppressedBy` and `FindingEvents.Actor`.

**Its pipeline comes later.** Building and deploying the dashboard is Issue 3 (#99), out of scope in this release (RepoScanner ADR-029). If the pipelines come back, this ADR gets a dated amendment.

**Branches and pull requests follow RepoScanner [ADR-020](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-020-branching-strategy-and-branch-policies.md&version=GBdevelop), as amended by RepoScanner ADR-029.** Work happens on `feature/<work-item-id>-<short-name>` branches and reaches `develop` only through a pull request. `develop` and `main` each require one reviewer (self-approval allowed), a linked work item and resolved comments, with no build validation policy. Commit messages start "This commit" and end with the task's `#<id>`.

**ADRs are numbered DASH-ADR-001 onwards.** This repository's decisions never take a RepoScanner number, so a bare "ADR-014" on the board always means RepoScanner's. A RepoScanner decision is cited here as "RepoScanner ADR-014". RepoScanner's ADR-001 to ADR-019 describe the whole system, the dashboard included, and still apply. The dashboard also follows RepoScanner [ADR-021](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-021-explicit-csharp-style-and-build-conventions.md&version=GBdevelop) (C# style and build conventions), [ADR-022](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-022-one-options-class-per-configuration-group.md&version=GBdevelop) (one options class per settings group, validated at start-up) and [ADR-028](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-028-json-log-lines-on-stdout-outside-development.md&version=GBdevelop) (JSON log lines outside Development).

## Consequences

Two models of the same tables exist, RepoScanner's and the dashboard's, and only the start-up check ties them together. Every RepoScanner migration stops the dashboard until someone checks the dashboard's copy against it and updates `ScanDatabaseSchema.ExpectedMigration`, even a migration that touches nothing the dashboard reads. That is deliberate: a renamed column fails at start-up with a line saying what to do, not on a page with "Invalid column name".

Build settings and package versions are copied from the enqueuer, which copied RepoScanner's, and are not kept in step. A later change to one repository's build rules is not carried to the others.

Anyone who can reach the app can use it until Easy Auth is turned on. Locally it listens on `localhost` only.

Nothing runs the tests on a pull request. `dotnet test`, with its 80% line coverage gate, is run by hand before a pull request is completed (RepoScanner ADR-029).

## Amendments

**2026-10-13 (#140):** the dashboard's Issues were renumbered in the order they are built, so the pipeline, "Issue 3 (#99)" above, is now Issue 7, and Scan now is Issue 3. Work item IDs are unchanged. The decision is otherwise unchanged.
