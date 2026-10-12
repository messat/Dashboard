# Issue 1: Solution skeleton and host (design)

- **Status:** Draft, for review
- **Date:** 2026-10-11
- **Work item:** Issue 1, #92 (tasks #93 to #96), under the epic Blazor Server dashboard (#85)
- **Branch:** `feature/92-solution-skeleton-and-host`

## Purpose

Scan now (Issue 2, #86) and every later dashboard page need a running app to sit in, and none exists: the `Dashboard` repository holds one README. This Issue builds that app: a Blazor Server app that starts on this machine, reads the scan database RepoScanner writes, and shows one page. It sends nothing and writes nothing.

```
[Browser] --SignalR--> [Dashboard: Blazor Server] --reads--> [SQL Server: RepoScanner database]
                                 |                                     ^
                                 | (Issue 2: Scan now)                 | writes
                                 +--> [scan-ondemand queue] --> [Scanner]
```

What happens when it starts:

1. The settings are checked. A missing or wrong setting is one line and exit code 2 (RepoScanner ADR-022).
2. The scan database is checked: it can be reached, and its newest migration is the one the dashboard was written for (decisions 10 to 12). If not, one line and exit code 1.
3. The web server starts. The home page shows how many repositories the scan database holds and which queue Scan now will send to.

## Success criteria

From Issue 1 (#92):

1. The app starts locally, reads the scan database and shows a page.
2. A missing or wrong setting stops the app.

Criterion 1 is met when `dotnet run --project src/Dashboard` against `.\SQLEXPRESS` shows the home page with the number of rows in `Repositories` (7 on 2026-10-11). Criterion 2 is met by a test (#95) and by the manual checks under Local setup.

## Decisions

Every decision was agreed in the design discussion on 2026-10-11, the UI library from mockups of the Repositories page, except the Fluent UI Blazor version in decision 21, which is proposed here, for review. Decisions 4, 9, 11 and 21 rest on `dotnet new`'s help, Microsoft's documentation and nuget.org, checked on 2026-10-11.

| # | Question | Decision | Reason |
|---|---|---|---|
| 1 | Where the code lives | Its own repository, `Dashboard`, in the Lumina project. `main` and `develop` both start at the one-line README (#93, 2026-10-11); `develop` is the default branch | Agreed 2026-10-02, like the enqueuer (ENQ-ADR-001). Recorded in DASH-ADR-001 (#93) |
| 2 | Branches, pull requests and commits | RepoScanner ADR-020 as amended by RepoScanner ADR-029, as the enqueuer: `feature/<work-item-id>-<short-name>` branches reach `develop` only through a pull request; `develop` and `main` each require one reviewer (self-approval allowed), a linked work item and resolved comments, with no build validation policy. Commit messages start "This commit" and end with the task's `#<id>` | One way of working across the three repositories. The branch policies are set by hand in Azure DevOps, as for the enqueuer (its #103) |
| 3 | ADR numbers | `DASH-ADR-001` onwards. A RepoScanner decision is cited as "RepoScanner ADR-014" | As ENQ-ADR-001: a bare "ADR-014" on the board always means RepoScanner's. RepoScanner's ADR-001 to ADR-019 describe the whole system, the dashboard included, and still apply |
| 4 | What kind of app | A Blazor Web App with the Interactive Server render mode applied at the top level, created with `dotnet new blazor --interactivity Server --all-interactive --empty` | This is Blazor Server (RepoScanner ADR-003): every page runs on the server over one SignalR circuit per user. The older `blazorserver` template, still installed on this machine, targets .NET 7 at the newest; since .NET 8 Blazor Server is the `blazor` template with Server interactivity. `--empty` leaves out the sample pages and styling |
| 5 | UI library | Fluent UI Blazor (`Microsoft.FluentUI.AspNetCore.Components`). No Bootstrap: removed if the template adds it | Chosen from mockups of the Repositories page against the template's Bootstrap and MudBlazor. Microsoft's own library; it looks like Microsoft 365, D365 and model-driven Power Apps, and has the grid, badges, message bars and dialogs the later pages need. Recorded in DASH-ADR-002 (#94) |
| 6 | How the dashboard reads the database | Its own copy of the data model: a `DashboardDbContext` and entities in `src/Dashboard/Data`, not a reference to RepoScanner's `RepoScanner.Data` | The dashboard never creates or changes tables: RepoScanner owns the schema and its migrations. Its own copy keeps the two repositories independent, as the enqueuer's own `ScanRequest` does (ENQ-ADR-001). A shared package would need a feed and a pipeline to publish it, which this release does not have (RepoScanner ADR-029); a project reference would tie the build to a RepoScanner clone beside it. Recorded in DASH-ADR-001 (#93) |
| 7 | What the copy maps | `Repositories`: `Id`, `AzureDevOpsId`, `ProjectName`, `Name`, `DefaultBranch`. `ScanRuns`: `Id`, `RepositoryId`, `Status`, `StartedUtc`. `ScanRunStatus` (`Running`, `Completed`, `PartiallyCompleted`, `Failed`) stored as text, as RepoScanner stores it | Only what Issues 1 and 2 read: the repository columns make the Scan now message (#88), the scan run columns give the latest status and start time (#87, #90). EF Core reads a subset of a table's columns. A table or column is added when a feature reads it, as a settings group is (RepoScanner ADR-022) |
| 8 | Writing | None in Issues 1 and 2. Queries use `AsNoTracking`; nothing calls `SaveChanges`; there is no migrations folder, and nothing calls `Migrate` or `EnsureCreated` | Scan now writes to the queue, not the database. Suppression will write `Findings` (`Status`, `SuppressedUntilUtc`, `SuppressedBy`, `SuppressionReason`, `ResolvedUtc`) and add `FindingEvents` rows, in an Issue not yet on the board. No new column is needed for it: all exist |
| 9 | DbContext lifetime | `AddDbContextFactory<DashboardDbContext>`: each query creates a context and disposes it | In Blazor Server a scoped service lives as long as the user's circuit, which can be hours, and a `DbContext` is not safe for concurrent use. Microsoft's guidance (ASP.NET Core Blazor with EF Core) is one context per operation, made by an injected factory |
| 10 | Keeping the copy in step | A start-up check: the newest `MigrationId` in `__EFMigrationsHistory` must equal `ScanDatabaseSchema.ExpectedMigration`, now `20260924190222_InitialCreate` | A RepoScanner migration that renames a column the copy maps would otherwise compile and fail at run time with "Invalid column name". The check stops the app at start-up instead, with a line saying what to do, as a wrong setting does. Chosen over a test only (catches drift only when the tests run) and over nothing |
| 11 | Start-up order and exit codes | `Program.RunAsync` validates the settings, then runs the schema check, then starts the web server, in that order in one method. Settings: exit 2. Database unreachable, no migrations or a different migration: exit 1. Each is one line with no stack trace | The order is written out, not left to the order hosted services start in. 2 for settings and 1 for everything else, as RepoScanner and the enqueuer |
| 12 | What the schema check says | `Scan database unreachable, dashboard not started: {Problem}`, naming the server and database and the first line of SQL Server's message. `Scan database schema does not match, dashboard not started: {Problem}`, either "the database is at migration X; the dashboard was written for Y. Check src/Dashboard/Data against RepoScanner's migrations, then update ScanDatabaseSchema.ExpectedMigration" or "no migrations are applied to {Database}. Run RepoScanner's dotnet ef database update first" | One line that says what to fix. The connection string is never logged, as it may hold a secret in Azure |
| 13 | The queue at start-up | Not contacted at start-up or by the home page. A missing queue is found on the first send (#89) | `id-dashboard` holds Storage Queue Data Message Sender on `scan-ondemand` only (RepoScanner ADR-014), which cannot read a queue's properties, so a check would be refused in Azure. The enqueuer finds a missing queue the same way (its Issue 3 design, decision 10) |
| 14 | The queue client | The enqueuer's `QueueClients`, with `Dashboard:` for `Enqueuer:`: `ConnectionString` (Azurite) or `ServiceUri` with `DefaultAzureCredential`, exactly one; `QueueMessageEncoding.None`; building it makes no network call; never creates a queue | Built now so moving to Azure is a settings change, as in the enqueuer. Plain UTF-8 JSON is what the scanner reads. #96 registers it; Issue 2 sends with it |
| 15 | Sign-in | None in this release. The app runs only on this machine. In Azure, Entra sign-in through App Service Easy Auth (RepoScanner ADR-003); who may sign in, the whole tenant or one group, is decided then | Nothing in Issues 1 and 2 needs to know who the user is: the scan request has no user field. Easy Auth exists only on App Service, which ADR-029 leaves out of this release. Suppression's `SuppressedBy` and `FindingEvents.Actor` will need a name. Recorded in DASH-ADR-001 (#93) |
| 16 | Program's shape | `Main` calls `RunAsync(args, configureServices)`, which returns the exit code, as the enqueuer's does. Unlike the enqueuer, it ends in `app.RunAsync()`: the web app keeps running until it is stopped | Tests run start-up with a bad setting or a fake migration history and read the exit code and the one line |
| 17 | Logging | Serilog, as the enqueuer: a start-up logger and the host's logger, readable text in `Development`, one JSON object per line elsewhere, `Dashboard:Logging:Format` (`Text` or `Json`) to override. The scanner's property names (`CorrelationId`, `ProjectName`, `RepositoryName`) | RepoScanner ADR-028. The same names mean one Log Analytics query on `CorrelationId` joins a Scan now click to the scan (scanner Issue 10), once Issue 2 logs it |
| 18 | Tests | NUnit, bUnit for components, and EF Core's SQLite provider in memory for the data model. A fake migration history for the schema check. `dotnet test` needs no SQL Server, no Azurite and no network | As RepoScanner's data tests use SQLite and the enqueuer's need no Azurite. bUnit renders Razor components in a test, so the pages count towards the 80% gate |
| 19 | Names | Project and namespace `Dashboard`, test project `Dashboard.Tests`, solution `Dashboard.sln`. The header reads "Code Repo Analysis" | As `Enqueuer`. "Code Repo Analysis" is the system's name (RepoScanner README) |
| 20 | The home page | `/` shows the number of rows in `Repositories` and the queue Scan now sends to, from the settings | Proves #96's wiring with no throwaway page: it stays as the home page. The Repositories page is #87's |
| 21 | New packages | `Microsoft.FluentUI.AspNetCore.Components` 5.0.0, `bunit` 2.11.3. Copied at RepoScanner's versions: `Microsoft.EntityFrameworkCore.SqlServer` and `.Sqlite` 10.0.12, `Azure.Storage.Queues` 12.27.1, `Azure.Identity` 1.21.0, `Microsoft.Extensions.Options.DataAnnotations` 10.0.12, the Serilog packages and the NUnit and coverlet packages | 5.0.0 is the first stable v5 (25 September 2026). 4.14.5 (30 September) is still patched, but new work is on v5, and starting on v4 means a major upgrade later. If v5 blocks #94, for example under bUnit, 4.14.5 is used and DASH-ADR-002 says why. Copied, not kept in step (ENQ-ADR-001) |
| 22 | New ADRs | DASH-ADR-001 (#93): own repository, own copy of the data model kept in step by the start-up check, no sign-in in this release, branches and ADR numbers, and that RepoScanner ADR-021, ADR-022 and ADR-028 are followed. DASH-ADR-002 (#94): Fluent UI Blazor | Decisions 1 to 3, 5, 6, 10, 15 and 17 |
| 23 | Where this document lives | `docs/design/`, and implementation plans in `docs/superpowers/plans/` | As RepoScanner and the enqueuer |

## Project layout

```
Dashboard.sln                                                          #94
global.json, Directory.Build.props, Directory.Packages.props,
.editorconfig, .gitignore (+ .superpowers/)                            #94

src/Dashboard/
  Dashboard.csproj                                                     #94
  Components/
    App.razor, Routes.razor, _Imports.razor                            #94
    Layout/MainLayout.razor   Fluent header, nav and body              #94
    Pages/Home.razor          heading (#94); count and queue (#96)
  Configuration/
    LoggingOptions                                                     #95
    DatabaseOptions, QueueOptions                                      #96
  Logging/ConsoleLogFormat                                             #95
  Data/
    DashboardDbContext, Repository, ScanRun, ScanRunStatus,
    RepositoryQueries (IRepositoryQueries)                             #96
    ScanDatabaseSchema, SchemaCheck, IMigrationHistory,
    SqlMigrationHistory, ScanDatabaseUnavailableException,
    ScanDatabaseSchemaException                                        #96
  Queue/QueueClients                                                   #96
  ExitCodes.cs                                                         #95
  Program.cs                  RunAsync (#95); database, queue, check (#96)
  appsettings.json, appsettings.Development.json                       #94, #96

tests/Dashboard.Tests/
  Dashboard.Tests.csproj                                               #94
  Components/HomeTests, MainLayoutTests                                #94, #96
  Configuration/LoggingOptionsTests (#95); DatabaseOptionsTests,
    QueueOptionsTests (#96)
  Data/DashboardDbContextTests, RepositoryQueriesTests,
    SchemaCheckTests, FakeMigrationHistory (test helper)               #96
  Queue/QueueClientsTests                                              #96
  ProgramTests                                                         #95, #96

docs/adr/README.md                                                     #93
docs/adr/DASH-ADR-001-own-repository-and-own-copy-of-the-data-model.md #93
docs/adr/DASH-ADR-002-fluent-ui-blazor.md                              #94
README.md                                                              #94, #95, #96
```

Classes are `sealed` or `static` and follow RepoScanner ADR-021, as in the enqueuer: explicit `using` directives, block-scoped namespaces, nullable on, warnings as errors.

## Data access (#96)

`DashboardDbContext` takes its options from whoever creates it, as RepoScanner's `ScannerDbContext` does: SQL Server from `Program`, SQLite in the tests. It maps the two tables of decision 7 by name, with `ScanRunStatus` stored as text (`HasConversion<string>()`, 20 characters, non-Unicode), the same column types RepoScanner's configurations give them.

`RepositoryQueries` is the one place pages read from. In this Issue it has `CountAsync()`. Issue 2 adds the Repositories page's query. It asks `IDbContextFactory<DashboardDbContext>` for a context per call and reads with `AsNoTracking`. Pages depend on `IRepositoryQueries`, so bUnit tests give them a fake.

## Start-up checks (#95, #96)

```
dotnet run
   |
[1] settings valid? ---------------- no --> one line, exit 2
   | yes
[2] database reachable? ------------ no --> one line, exit 1
   | yes
[3] newest migration = expected? --- no --> one line, exit 1
   | yes
web server starts, pages served
```

1. `RunAsync` builds the app, then calls `IStartupValidator.Validate()`, which runs every `ValidateOnStart` registration before anything else. (.NET 11 marks `IStartupValidator` obsolete in favour of `IAsyncStartupValidator`; with warnings as errors, moving to .NET 11 means switching to it.) An `OptionsValidationException` is caught as in the enqueuer: `Invalid configuration, dashboard not started: {ValidationFailures}`, exit 2.
2. `SchemaCheck.CheckAsync` asks `IMigrationHistory` for the newest migration. `SqlMigrationHistory` runs `SELECT TOP 1 MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC` through a context from the factory. EF Core's migration IDs start with a timestamp, so the newest sorts last. A `SqlException` on connecting throws `ScanDatabaseUnavailableException`.
3. No row, or SQL Server's error 208 (the table does not exist), throws `ScanDatabaseSchemaException` for "no migrations are applied". A different ID throws it for "the database is at migration X". The lines are decision 12's.
*After #96, 2026-10-12: the newest migration is read with EF Core's `GetAppliedMigrationsAsync`, which returns nothing when the table does not exist, rather than the `SELECT` and SQL Server error 208 described above. The behaviour is the same, and it can be tested against SQLite. A database that does not exist, or that the login cannot open (SQL Server error 4060), is also reported as having no migrations, since EF Core treats both as not there. After the final review, the line names all three causes: `no migrations are applied to {Database}: it has none, does not exist, or this login cannot open it. Run RepoScanner's dotnet ef database update, or give this login access to it`.*

4. Only then does `RunAsync` call `app.RunAsync()`. On success it logs `Scan database {Server}/{Database} at migration {MigrationId}`.

`db_datareader` is enough to read `__EFMigrationsHistory`, so the check needs no more than ADR-008 gives `id-dashboard`.

## The home page (#96)

The page sits in the Fluent layout: a header reading "Code Repo Analysis", a nav with Home (the Repositories link arrives with #87), and the body.

| State | What it shows |
|---|---|
| Loading | A progress ring |
| Read | "Scan database: 7 repositories" |
| No rows | "Scan database: 0 repositories. The scanner adds a repository the first time it scans it" |
| The read fails | A Fluent message bar, "Can't read the scan database right now. The error is in the log", and an Error log line with the exception. The circuit is not lost |
| Always | "Scan now sends to scan-ondemand", from `QueueOptions.Name`. The queue is not contacted (decision 13) |

A database that fails after start-up is the "read fails" row. Reloading the page tries again.

*After the final review, 2026-10-12: a page view renders twice, prerendered on the server and again when the browser's circuit connects. The page streams its loading state while prerendering reads (`[StreamRendering]`), so the browser shows the spinner at once rather than a blank page, and it persists what it found for the second render (`PersistentComponentState`), so one page view reads the database once and logs at most one Error line. Checked in the Browser pane: one read per page view.*

## Settings

Each group is a sealed record bound to its own section and validated at start-up (RepoScanner ADR-022). A group is added by the task that first reads it.

| Setting | Required | Local value | Notes |
|---|---|---|---|
| `Dashboard:Database:ConnectionString` | Yes | User environment variable `Dashboard__Database__ConnectionString` | Windows authentication to `.\SQLEXPRESS`, database `RepoScanner`. Never in a committed file (RepoScanner ADR-007). Must parse as a SQL Server connection string naming a server and a database. In Azure, Entra authentication as `id-dashboard` (Issue 3) |
| `Dashboard:Queue:Name` | Yes | `scan-ondemand` in `appsettings.json` | The only queue the dashboard sends to (RepoScanner ADR-011) |
| `Dashboard:Queue:ConnectionString` | One of these two | `UseDevelopmentStorage=true` in `appsettings.Development.json` | Azurite. Must be one the storage SDK can read. The message never holds the value |
| `Dashboard:Queue:ServiceUri` | One of these two | | Azure only: an absolute `https` URL, with `DefaultAzureCredential`. `AZURE_CLIENT_ID` picks `id-dashboard` (Issue 3) |
| `Dashboard:Logging:Format` | No | | `Text` or `Json`, any case. Not set: text in `Development`, JSON elsewhere |

## Local setup

1. SQL Server Express (`.\SQLEXPRESS`) with RepoScanner's database and its migrations applied (RepoScanner README, Database and migrations).
2. Once, then open a new terminal:

   ```powershell
   setx Dashboard__Database__ConnectionString "Server=.\SQLEXPRESS;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True"
   ```

3. `dotnet run --project src/Dashboard`, then open the `https://localhost` address it prints. Expected: the home page with 7 repositories.

Azurite is not needed until Issue 2 sends. Manual checks for the pull request, with what each printed:

- A missing setting: clear the variable in the terminal (`$env:Dashboard__Database__ConnectionString = ""`) and run. Expected: one line starting `Invalid configuration`, `$LASTEXITCODE` 2.
- No migrations: run with `-- --Dashboard:Database:ConnectionString "Server=.\SQLEXPRESS;Database=master;Trusted_Connection=True;TrustServerCertificate=True"`. Expected: one line saying no migrations are applied to `master`, `$LASTEXITCODE` 1.
- Unreachable: run with `Server=.\NOSUCHINSTANCE` in the same way. Expected: one line starting `Scan database unreachable`, `$LASTEXITCODE` 1.

## README

- **What it is:** one paragraph and the diagram from Purpose.
- **Build and test:** `dotnet build`, `dotnet test` and the coverage gate (#94).
- **Run locally:** the Local setup above (#96).
- **Settings:** the table above (#95, #96).
- **Start-up checks and exit codes:** the three checks, their lines and codes, and what to do when the migration changes (#95, #96).
- **Known limitations:** those below.

## Testing

Each task is written test first. `dotnet test` needs no SQL Server, no Azurite and no network. bUnit tests register Fluent UI's services and set JavaScript interop to loose, so Fluent components render without a browser.

| Task | Tests |
|---|---|
| #93 | None: an ADR |
| #94 | `HomeTests`: the page renders its heading inside the layout. `MainLayoutTests`: the header reads "Code Repo Analysis" and the nav links Home. The coverage gate runs on `Dashboard` |
| #95 | `LoggingOptionsTests`: `Text` and `Json` in any case are accepted, anything else fails naming the setting. `ProgramTests`: a wrong `Dashboard:Logging:Format` exits 2 with one line starting `Invalid configuration` and no stack trace; text and JSON lines as the format says |
| #96 | `DatabaseOptionsTests`: missing, unparseable, and missing server or database each fail naming the setting. `QueueOptionsTests`: missing name; neither or both of `ConnectionString` and `ServiceUri`; a relative or `http` `ServiceUri`; an unreadable connection string. `QueueClientsTests`: a connection string and a service URI each give a client for the named queue with no network call. `DashboardDbContextTests` (SQLite): a repository and its scan runs read back; `Status` is stored as the text `Running`. `RepositoryQueriesTests`: the count. `SchemaCheckTests` with `FakeMigrationHistory`: the expected ID passes; another ID, no row and a missing table each throw `ScanDatabaseSchemaException` with decision 12's wording; a connection failure throws `ScanDatabaseUnavailableException` naming the server and database and not the connection string. `HomeTests` with a fake `IRepositoryQueries`: the count, zero rows, the error bar when the read throws, and the queue name. `ProgramTests`: two missing settings are one line; a mismatched migration exits 1 with one line starting `Scan database schema does not match` |

The 80% line coverage gate on the `Dashboard` project is run by hand before each pull request is completed (RepoScanner ADR-029).

## Order of work

One task at a time, stopping after each for review, then a commit whose message starts "This commit" and ends with its task number:

1. **#92** This design document.
2. **#93** DASH-ADR-001 and the ADR index. The repository and its first commit were made under #93 on 2026-10-11.
3. **#94** The solution and both projects with the build settings, Fluent UI Blazor and its layout, the empty Home page and its test, `.gitignore` and `.editorconfig`, DASH-ADR-002, and the README's build and test section.
4. **#95** `Program.RunAsync`, `ExitCodes`, Serilog with `LoggingOptions` and `ConsoleLogFormat`, the exit 2 test, and the README's settings and exit codes.
5. **#96** `DatabaseOptions`, `QueueOptions`, `QueueClients`, the data model, `RepositoryQueries`, the schema check, the home page's count and queue name, the README's run section, and the manual checks in the pull request.

## Not in Issue 1

| Item | Where it is on the board |
|---|---|
| The Repositories page, the scan request, sending to `scan-ondemand`, the Scan now button, and Scan now end to end | Issue 2 (#87 to #91) |
| How two repositories with the same name show (the local database has two `victim-repo` rows with different Azure DevOps IDs) | Issue 2 (#87) |
| App Service Linux B1 and its settings, Easy Auth, `id-dashboard`'s roles, and the pipeline | Issue 3 (#97 to #99), out of scope in this release (RepoScanner ADR-029) |
| Who may sign in, the whole tenant or one group | When the dashboard is deployed (decision 15) |
| A findings page, and suppressing or resolving a finding, which write `Findings` and `FindingEvents` | Not yet on the board |

## Known limitations

- Every RepoScanner migration stops the dashboard until `ScanDatabaseSchema.ExpectedMigration` is updated, even one that touches nothing the dashboard reads. This is deliberate: someone checks the copy each time.
- The two copies of the data model are tied together only by that check (decision 10).
- Locally the dashboard connects to SQL Server as you, with Windows authentication and your rights. RepoScanner ADR-008's read and write only identity applies in Azure, as `id-dashboard`. The code never changes the schema.
- Anyone who can reach the app can use it: there is no sign-in (decision 15). Locally it listens on `localhost` only.
- A missing or unreachable queue shows only when Scan now sends (Issue 2).
