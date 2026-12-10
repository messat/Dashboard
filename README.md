# Dashboard

The Code Repo Analysis Dashboard: a .NET 10 Blazor Server web app where Blacklight's developers see what RepoScanner found in their Azure DevOps repositories and act on it. It runs on Azure App Service behind Microsoft sign-in, and it:

- **shows** how healthy the repositories are: open findings by severity and by type, and which repositories failed their last scan, have not been scanned for 7 days or have anything Critical open,
- **lists** every repository, finding and scan run, with filters kept in the page's address so a view can be shared,
- **triages** findings: mark one a false positive, mark it resolved, or reopen it, with each change saved in the finding's history,
- **queues** a scan of one repository with Scan now, and shows that scan from Requested to its result.

It is one part of Code Repo Analysis. The [Enqueuer](https://github.com/messat/Enqueuer) puts one scan request per repository on the nightly queue at 02:00 UTC, and [RepoScanner](https://github.com/messat/RepoScanner)'s scanner clones and scans each repository and saves what it finds in the scan database this dashboard reads. RepoScanner owns that database, and its pipeline deploys the dashboard.

## Demo

<a href="https://www.youtube.com/watch?v=RfSHf4KlVD0"><img src="https://img.youtube.com/vi/RfSHf4KlVD0/maxresdefault.jpg" alt="Code Repo Analysis Dashboard demo video" width="640"></a>

## About this repository

This GitHub repository is a copy of the working repository in Azure DevOps, with its full history from the first commit on 2026-10-11. That's why the docs and commit messages refer to Azure DevOps:

- Numbers such as `#92` or `#138` are work items on the project's Azure Boards. Each Issue has its own `feature/` branch, named with its number: Issue 1 is `#92` (`feature/92-solution-skeleton-and-host`), and Issue 6 is `#132`.
- `Merged PR 25` and the like are pull requests in Azure DevOps. `develop` holds the finished work from Issues 1 to 6; `main` receives it as a release.
- `DASH-ADR-001` and the like are this repository's decision records, in [docs/adr](docs/adr/README.md). `RepoScanner ADR-0nn` and `RepoScanner Issue n` are RepoScanner's: the docs link them in Azure DevOps, and the same files are in [RepoScanner's docs/adr](https://github.com/messat/RepoScanner/tree/main/docs/adr).

## How it works

```mermaid
flowchart LR
    USER["Developer's browser"]

    subgraph WEB["App Service web app<br/>app-reposcanner-dashboard-dev"]
        AUTH["Easy Auth<br/>Microsoft sign-in"]
        APP["Dashboard (this repo)<br/>Blazor Server"]
    end

    DB[("Azure SQL<br/>scan database")]
    QO[["scan-ondemand<br/>Azure Storage queue"]]
    QN[["scan-nightly<br/>Azure Storage queue"]]
    ENQ["Enqueuer<br/>02:00 UTC"]
    SCAN["RepoScanner scanner<br/>clone + scan"]

    USER -- "HTTPS + SignalR" --> AUTH
    AUTH --> APP
    APP -- "reads, and triage writes" --> DB
    APP -- "Scan now: JSON request +<br/>correlation ID" --> QO
    ENQ --> QN
    QN --> SCAN
    QO --> SCAN
    SCAN -- "scan runs + findings" --> DB
```

1. **Signing in.** In Azure, Easy Auth, App Service's built-in sign-in, sends anyone who is not signed in to Microsoft's sign-in page, and lets in anyone in the Blacklight tenant. Locally there is no sign-in.
2. **Starting.** The app checks its settings, then that the scan database can be reached and is at the migration the dashboard was written for. If not, it stops with one line saying what to fix.
3. **Reading.** Every page runs on the server and updates the browser over a live SignalR connection. Pages read the scan database again every 10 seconds, so a new scan or finding shows without a reload.
4. **Triage.** The dashboard's only writes. Each one saves only if the finding has not changed since the page read it.
5. **Scan now.** A click puts a scan request on `scan-ondemand`: a small JSON message naming the repository, in the same format the enqueuer sends, with a new correlation ID that every log line about that scan carries. RepoScanner's on-demand job scans it, and the row shows Requested, then Running, then the result.

## Tech stack

- .NET 10 Blazor Web App, with every page running on the server (Interactive Server mode)
- Fluent UI Blazor 5.0 for the components, icons and theme, in Blacklight's accent colour
- Home's charts drawn in Razor and SVG, with no chart library
- EF Core with the SQL Server provider, using the dashboard's own copy of the scan database's tables, and SQLite in memory for the data tests
- Azure Storage Queues, reached in Azure with the app's managed identity (an identity Azure gives the app, so it holds no password), and through Azurite, the local storage emulator, on your machine
- Serilog: text in Development, one JSON object per line everywhere else
- NUnit and bUnit, with coverlet enforcing 80% line coverage
- Azure App Service (Linux) with Easy Auth, and Azure SQL Database, deployed by RepoScanner's Azure Pipelines pipeline

## Quick start

Fill a scan database from RepoScanner's pretend repositories, whose secrets are fake and whose insecure code is there on purpose, and open the dashboard on it. It needs the .NET 10 SDK, SQL Server on your machine (Express is enough) with Windows authentication, and an internet connection for nuget.org. The commands are PowerShell.

1. Run the tests. They need no setup:

   ```
   dotnet test Dashboard.sln
   ```

2. Clone RepoScanner beside this repository and build it:

   ```
   git clone https://github.com/messat/RepoScanner.git ..\RepoScanner
   dotnet build ..\RepoScanner\RepoScanner.sln
   ```

3. Save the database's connection string for the scanner and for the dashboard. Change `.\SQLEXPRESS` if your SQL Server has another name:

   ```powershell
   setx Scanner__Database__ConnectionString "Server=.\SQLEXPRESS;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True"
   setx Dashboard__Database__ConnectionString "Server=.\SQLEXPRESS;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True"
   ```

4. Open a new terminal, so it sees the variables. From RepoScanner's folder, create the database and scan the three pretend repositories:

   ```
   dotnet tool restore
   dotnet ef database update --project src/RepoScanner.Data --startup-project src/RepoScanner.Data
   dotnet run --project src/RepoScanner.Scanner -- --path tests/fixtures/secrets-repo
   dotnet run --project src/RepoScanner.Scanner -- --path tests/fixtures/patterns-repo
   dotnet run --project src/RepoScanner.Scanner -- --path tests/fixtures/packages-repo
   ```

5. Back in this repository's folder, run the dashboard and open `http://localhost:5196`:

   ```
   dotnet run --project src/Dashboard
   ```

The pretend repositories are local folders, not Azure DevOps repositories, so they have no Scan now button (see [Scan now locally](#scan-now-locally)). Triage works on them.

## Project structure

```text
Dashboard/
|-- Dashboard.sln
|-- global.json                pins the .NET SDK version
|-- Directory.Build.props      build settings shared by every project, and the coverage gate
|-- Directory.Packages.props   every NuGet package version, set once
|-- .editorconfig              code style rules, enforced during build
|-- docs/
|   |-- adr/                   decision records
|   |-- design/                one design per Issue
|   |   `-- mockups/           the screen mockups the pages were built from
|   `-- contracts/             the scan request example, copied from RepoScanner
|-- src/Dashboard/
|   |-- Components/
|   |   |-- Layout/            the shell: header, nav, footer and theme
|   |   |-- Pages/             Home, Repositories, Findings, a finding's page and Scan activity
|   |   |-- Overview/          Home's cards, charts and Needs attention list
|   |   `-- Shared/            badges, the page header, filters in the address and the 10-second re-read
|   |-- Data/                  the dashboard's copy of the scan database's tables, its reads and the triage writes
|   |-- Queue/                 Scan now: the scan request, and sending it to scan-ondemand
|   |-- Configuration/         settings, checked when the app starts
|   |-- Branding/              the accent colour
|   |-- Logging/               text or JSON log lines
|   |-- wwwroot/               app.css, tokens.css (the dashboard's own colours) and the logo
|   `-- Program.cs             host, start-up checks and exit codes
`-- tests/Dashboard.Tests/     NUnit and bUnit tests
```

## Pages

Every page shares one shell: a header, the nav on the left (a drawer at 1024 px or narrower) and a footer with the scan database's repository count. Pages read again every 10 seconds while they are open.

| Page | Address | What it shows |
|---|---|---|
| Home | `/` | Cards for open, Critical and High findings, repositories scanned and the last scan; open findings per repository and by type; and a Needs attention list of repositories that failed their last scan, have not been scanned for 7 days or have anything Critical open. Everything links to the findings or scans behind it |
| Repositories | `/repositories` | Every repository the scanner has seen, with its last scan, its open findings and a Scan now button |
| Findings | `/findings` | Every finding, worst first, 50 a page, filtered by status, severity, type, repository and a text search, with triage buttons on each row |
| A finding | `/findings/{id}` | One finding: where it is, what the rule means and how to fix it, its evidence (a secret only as a masked preview), its history and the triage actions |
| Scan activity | `/scans` | Every scan run, newest first, 50 a page, with its status and how long it took, filtered by repository and status |

Findings and Scan activity keep their filters in the address, so a filtered view can be bookmarked or shared, such as `/findings?severity=Critical&type=Secret` or `/scans?repo=3&status=Failed`. A value the page does not know is ignored.

## Triage

| Action | What it saves |
|---|---|
| Mark false positive | Suppressed, with a reason, which is required, and an end date, 14 days ahead to start with, or none. Once the date has passed, the finding counts as Open again |
| Mark resolved | Resolved. The next scan reopens it if the code is still there |
| Reopen | Open again, for a Suppressed or Resolved finding |

Each action also saves an event in the finding's history, with the name of the account the dashboard runs under: locally, your Windows account. Mark false positive and Mark resolved have an Undo in their toast for a few seconds. A save goes through only if the finding has not changed since the page read it; if it has, the page reads it again and says so. Anyone who can use the dashboard can triage: there are no roles and no second approver.

In Azure the account the dashboard runs under is App Service's, the same for everyone, so a change made there would not say who made it. Saving the signed-in person's name instead is still to do, and until then the triage buttons are not to be used in Azure.

## Build and test

Needs the .NET 10 SDK: 10.0.401, or a later feature band, as `global.json` sets.

```
dotnet build Dashboard.sln
dotnet test Dashboard.sln
```

`dotnet test` fails if line coverage of the `Dashboard` project drops below 80%; add `--tl:off` to see the coverage table. The tests need no database, no Azurite and no network. RepoScanner's pipeline runs them after every merge into `develop`, but nothing runs them on a pull request, so run them before completing one.

## Scan now locally

Scan now needs a repository from Azure DevOps in the scan database, which RepoScanner adds when it scans from its queue (see its [Scan from the queue locally](https://github.com/messat/RepoScanner#scan-from-the-queue-locally)), and Azurite with the queue. The dashboard starts without Azurite: it only contacts the queue on a click.

1. Start Azurite in a terminal of its own:

   ```
   npm install -g azurite
   azurite --location c:\azurite_data
   ```

2. Create the queue and its poison queue, once. The dashboard never creates them:

   ```powershell
   "scan-ondemand", "scan-ondemand-poison" | ForEach-Object { az storage queue create --name $_ --connection-string "UseDevelopmentStorage=true" --only-show-errors --output none }
   ```

3. Click Scan now on a repository. The row shows Requested, and the dashboard logs `Queued {project}/{repository} with correlation {id} for Scan now`.
4. Within 2 minutes, run the scanner on `scan-ondemand` from RepoScanner's folder, as locally nothing starts it for you:

   ```powershell
   $env:Scanner__Queue__Name = "scan-ondemand"
   dotnet run --project src/RepoScanner.Scanner
   ```

   The row shows Running, then the result, and the scanner's log lines carry the same correlation ID.

If the scanner has not started the scan within 2 minutes, the row goes back to what the database says and an info bar says the scan has not started yet; the message stays on the queue. If Azurite is not running, the click fails after about 15 seconds with an error bar.

## Settings

Settings are checked when the app starts. As environment variables, `:` becomes `__`.

| Setting | Notes |
|---|---|
| `Dashboard:Database:ConnectionString` | Required. The scan database. Locally a user environment variable (see [Quick start](#quick-start)); never logged |
| `Dashboard:Queue:Name` | Required. `scan-ondemand`, in `appsettings.json` |
| `Dashboard:Queue:ConnectionString` | One of these two is required. Azurite locally, in `appsettings.Development.json` |
| `Dashboard:Queue:ServiceUri` | One of these two is required. Azure only: the queue service's `https` address, used with the managed identity |
| `Dashboard:Logging:Format` | Optional. `Text` or `Json`. Not set: text in Development, JSON everywhere else |

## Theme and colours

The dashboard is light only, in Blacklight's accent, `#9D2F84`, set once in `src/Dashboard/Branding/Brand.cs`. Every other colour is one of Fluent's or one of the dashboard's own in `src/Dashboard/wwwroot/css/tokens.css`, and a test fails if a component holds a hex colour.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | The app served until it was stopped |
| 1 | The scan database could not be reached or is not at the migration the dashboard was written for, or something unexpected went wrong, logged in full |
| 2 | A setting is missing or wrong, so the app did not start |

A start-up failure is one line saying what to fix, such as:

```
[13:28:39 FTL] Dashboard.Program: Invalid configuration, dashboard not started: ["DataAnnotation validation failed for 'LoggingOptions' members: 'Format' with the error: 'Dashboard:Logging:Format must be Text or Json'."]
```

**When RepoScanner adds a migration**, the dashboard stops until its copy of the tables is checked: change any table or column in `src/Dashboard/Data` that the migration touches, then set `ScanDatabaseSchema.ExpectedMigration` to the new migration's ID.

## Deployment

The dashboard runs in the dev environment as the web app `app-reposcanner-dashboard-dev`, in the resource group `RepoAnalysis-dev` in UK West. This repository has no pipeline of its own: RepoScanner's pipeline deploys it, after the scanner, so the database is always migrated before the dashboard starts. A merge into `develop` in Azure DevOps, here or in RepoScanner:

1. builds and tests both apps,
2. applies RepoScanner's migrations to Azure SQL and deploys the scanner,
3. checks that Easy Auth is on and requires sign-in, puts the web app's settings back, and deploys the dashboard.

The pipeline runs in Azure DevOps, so a change made here on GitHub runs nothing. The whole environment is described in RepoScanner's README, [Deployment](https://github.com/messat/RepoScanner#deployment).

| Setting | Value |
|---|---|
| App Service plan | `dashboard-plan-dev`, Linux B1, .NET 10 |
| Identity | `id-dashboard`, a managed identity that can read and write rows in the scan database and can only send messages to `scan-ondemand` |
| Sign-in | Easy Auth with Microsoft sign-in, required for every request, for anyone in the Blacklight tenant. It was turned on by hand once, as in RepoScanner's [Easy Auth (once, by hand)](https://github.com/messat/RepoScanner#easy-auth-once-by-hand) |
| `Dashboard__Database__ConnectionString` | `RepoScanner` on `sql-reposcanner-dev`, signing in as `id-dashboard` |
| `Dashboard__Queue__ServiceUri` | `https://strreposcannerdev.queue.core.windows.net` |

## Known limitations

- Scan now works only for a repository the nightly scan has already added to the scan database.
- Each RepoScanner migration stops the dashboard until `ScanDatabaseSchema.ExpectedMigration` is updated to match. This is on purpose, so someone checks the dashboard's copy of the tables each time.
- There is one environment, dev. In Azure the dashboard's own log is not kept in Log Analytics, and there is no health page or alert rule.
