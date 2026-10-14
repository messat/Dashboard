# Dashboard

The Code Repo Analysis Dashboard: the Blazor Server app where Blacklight's developers see what RepoScanner found in their Azure DevOps repositories and ask for a scan. It reads the scan database RepoScanner writes and, from Issue 3, sends Scan now requests to `scan-ondemand`. The decisions behind it are in [docs/adr](docs/adr/README.md), and each Issue's design is in [docs/design](docs/design).

Every page sits in the same shell, from the mockups in [docs/design/mockups](docs/design/mockups): a white header with the app's name and the Blacklight logo, the nav on the left, and a footer strip with the scan database's repository count and the queue Scan now sends to. At 1024 px or narrower the nav moves into a drawer, opened by the header's menu button. Each page starts with the same title, subtitle and toolbar (`PageHeader`).

```
[Browser] --SignalR--> [Dashboard: Blazor Server] --reads--> [SQL Server: RepoScanner database]
                                 |                                     ^
                                 | (Issue 3: Scan now)                 | writes
                                 +--> [scan-ondemand queue] --> [Scanner]
```

## Build and test

Needs the .NET 10 SDK: 10.0.401, or a later feature band, as `global.json` sets.

```
dotnet build Dashboard.sln
dotnet test Dashboard.sln
```

`dotnet test` fails when line coverage of the `Dashboard` project drops below 80%. This release has no pipeline (RepoScanner ADR-029), so run it before completing a pull request. In an interactive terminal, add `--tl:off` to see the coverage table. The tests need no network beyond this machine: component tests render the pages with bUnit, and one test starts the app on a free local port and asks it for its home page.

## Run locally

The dashboard reads RepoScanner's scan database and never changes it (DASH-ADR-001). It needs SQL Server Express (`.\SQLEXPRESS`) with RepoScanner's database and its migrations applied: see "Database and migrations" in RepoScanner's README.

1. Set the connection string once, as a user environment variable, so it is never in a committed file (RepoScanner ADR-007). It uses Windows authentication, so it holds no password:

   ```powershell
   setx Dashboard__Database__ConnectionString "Server=.\SQLEXPRESS;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True"
   ```

2. Open a new terminal, or restart Visual Studio or VS Code, so it sees the variable.
3. Start Azurite, the local storage emulator, in a terminal of its own, as for the scanner. `--location` keeps the queues and messages between restarts:

   ```
   npm install -g azurite
   azurite --location c:\azurite_data
   ```

   Then create `scan-ondemand`, the queue Scan now sends to, and the scanner's poison queue, `scan-ondemand-poison`, once. The dashboard never creates them: in Azure its identity may only add messages (Issue 3 design, decision 19). Creating one that exists already does nothing:

   ```powershell
   "scan-ondemand", "scan-ondemand-poison" | ForEach-Object { az storage queue create --name $_ --connection-string "UseDevelopmentStorage=true" --only-show-errors --output none }
   ```

   RepoScanner's `scripts/enqueue-local.ps1` creates them too, but adds a message as well.

4. Run the app and open the address it prints:

   ```
   dotnet run --project src/Dashboard
   ```

   It logs where it is reading from, then serves the home page, with the scan database's repository count in the footer:

   ```
   [16:04:50 INF] Dashboard: Dashboard starting in Development
   [16:04:50 INF] Dashboard: Scan database .\SQLEXPRESS/RepoScanner at migration 20260924190222_InitialCreate
   [16:04:50 INF] Dashboard: Scan requests go to scan-ondemand
   [16:04:50 INF] Microsoft.Hosting.Lifetime: Now listening on: http://localhost:5196
   ```

## Settings

Each group of settings is checked when the app starts (RepoScanner ADR-022). A missing or wrong value stops it with one line and exit code 2, before anything is served.

| Setting | Required | Notes |
|---|---|---|
| `Dashboard:Logging:Format` | No | `Text` or `Json`, in any case. Not set: text in `Development`, one JSON object per line everywhere else (RepoScanner ADR-028) |
| `Dashboard:Database:ConnectionString` | Yes | The scan database: a SQL Server connection string naming a server and a database. Locally the user environment variable above. Never logged: the app names only the server and database |
| `Dashboard:Queue:Name` | Yes | `scan-ondemand`, in `appsettings.json`: the only queue the dashboard sends to (RepoScanner ADR-011) |
| `Dashboard:Queue:ConnectionString` | One of these two | `UseDevelopmentStorage=true` (Azurite), in `appsettings.Development.json` |
| `Dashboard:Queue:ServiceUri` | One of these two | Azure only: an absolute `https` URL, used with the app's managed identity |

`dotnet run` starts the app in `Development`, from `src/Dashboard/Properties/launchSettings.json`, and prints the address to open: `Now listening on: http://localhost:5196`.

## Theme and colours

The dashboard is light only, in Blacklight's accent, `#9D2F84`, with Fluent UI Blazor's components and colours (DASH-ADR-002).

- **The accent** is in one place, `src/Dashboard/Branding/Brand.cs`. `BrandTheme` applies it through Fluent's theme service once the browser connects, and Fluent saves it in the browser, so later visits load in it straight away.
- **Every other colour** is one of Fluent's tokens, such as `var(--colorNeutralBackground1)`, or one of the dashboard's own in `src/Dashboard/wwwroot/css/tokens.css`: severity, status and finding type, from `docs/design/mockups/Tokens.dc.html`.
- **No hex colours in components.** A test fails when any `.razor` or `.razor.css` file under `Components` holds one, other than the Blazor template's `ReconnectModal.razor.css`, so a new colour goes in `tokens.css` with a test of its value.

## Start-up checks and exit codes

| Exit code | Meaning |
|---|---|
| 0 | The app served until it was stopped |
| 1 | The scan database could not be reached, or is not at the migration the dashboard was written for; or something unexpected went wrong, and the last line, `Dashboard failed`, has the full error |
| 2 | A setting is missing or wrong; the app did not start |

A wrong setting gives one line and no stack trace, naming what to fix. For example, `dotnet run --project src/Dashboard -- --Dashboard:Logging:Format Xml` prints:

```
[13:28:39 FTL] Dashboard.Program: Invalid configuration, dashboard not started: ["DataAnnotation validation failed for 'LoggingOptions' members: 'Format' with the error: 'Dashboard:Logging:Format must be Text or Json'."]
```

and exits with code 2.

Before serving anything, the app checks the scan database: it must be reachable, and its newest migration in `__EFMigrationsHistory` must be the one the dashboard's copy of the model was written for, `ScanDatabaseSchema.ExpectedMigration` (DASH-ADR-001). If not, it prints one line and exits with code 1:

```
Scan database unreachable, dashboard not started: .\NOSUCHINSTANCE/RepoScanner: A network-related or instance-specific error occurred while establishing a connection to SQL Server. ...
Scan database schema does not match, dashboard not started: no migrations are applied to master: it has none, does not exist, or this login cannot open it. Run RepoScanner's dotnet ef database update, or give this login access to it
```

**When RepoScanner adds a migration**, the dashboard stops with `the database is at migration X; the dashboard was written for Y`. Read RepoScanner's new migration, change any table or column in `src/Dashboard/Data` that it touches, then set `ScanDatabaseSchema.ExpectedMigration` to the new migration's ID.

## Known limitations

- Every RepoScanner migration stops the dashboard until `ScanDatabaseSchema.ExpectedMigration` is updated, even one that touches nothing the dashboard reads. This is deliberate: someone checks the copy each time.
- The two copies of the data model, RepoScanner's and the dashboard's, are tied together only by that check.
- Locally the dashboard connects to SQL Server as you, with your rights. RepoScanner ADR-008's read and write only identity applies in Azure, as `id-dashboard`. The code never changes the schema.
- Anyone who can reach the app can use it: there is no sign-in until Easy Auth on App Service (DASH-ADR-001). Locally it listens on `localhost` only.
- On a browser's first visit, Fluent's own colours can show until the browser connects and the theme is applied; later visits load in the theme.
