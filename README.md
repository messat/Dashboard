# Dashboard

The Code Repo Analysis Dashboard: the Blazor Server app where Blacklight's developers see what RepoScanner found in their Azure DevOps repositories and ask for a scan. It reads the scan database RepoScanner writes and sends Scan now requests to `scan-ondemand`. The Repositories page lists every repository the scanner has seen, with its last scan and its open findings, and each row has a Scan now button that puts one scan request on the queue. The page re-reads every 10 seconds, so a scan can be watched from Requested to its result. The decisions behind it are in [docs/adr](docs/adr/README.md), and each Issue's design is in [docs/design](docs/design).

Every page sits in the same shell, from the mockups in [docs/design/mockups](docs/design/mockups): a white header with the app's name and the Blacklight logo, the nav on the left, and a footer strip with the scan database's repository count and the queue Scan now sends to. At 1024 px or narrower the nav moves into a drawer, opened by the header's menu button. Each page starts with the same title, subtitle and toolbar (`PageHeader`).

```
[Browser] --SignalR--> [Dashboard: Blazor Server] --reads--> [SQL Server: RepoScanner database]
                                 |                                     ^
                                 | (Scan now: one message per click)   | writes
                                 +--> [scan-ondemand queue] --> [Scanner]
```

## Pages

| Page | Address | What it shows |
|---|---|---|
| Home | `/` | How healthy the repositories are right now. Five cards: open findings, Critical, High, repositories scanned and the last scan. A bar per repository of its open findings by severity, a donut of open findings by type, and a Needs attention list of repositories whose last scan failed, that have not been scanned for 7 days or more, or that have anything Critical open. Every card, bar segment, slice and line is a link to the findings, repositories or scans behind it. It only reads |
| Repositories | `/repositories` | Every repository the scanner has seen, its last scan and its open findings, with a Scan now button on each row. A click on a row, or on a repository's name, opens that repository's findings |
| Findings | `/findings` | Every finding the scanner has recorded, worst severity first, then most recently seen: its type, name, repository, location (file and line), when it was first and last seen, and its status, 50 findings a page. Open findings show to start with, and the status buttons switch to Suppressed, Resolved or All. A false positive whose end date has passed counts as Open, as the scanner's next scan will make it. Severity and type chips, a repository select and a search over file path, message, package name, advisory address and rule title narrow it, and Clear filters comes back. A click on a row, or on a finding's name, goes to `/findings/{id}`. Each row has a button to triage it, as under Triage below |
| A finding | `/findings/{id}` | One finding. The header gives its severity, name and status, then its type, its number and when it was first and last seen, and a bar under it says why a finding is Suppressed (who marked it false positive, when, why, and until when), why a false positive whose end date has passed counts as Open, or whether a person or the scanner resolved it. Where: the repository, which links to its findings, its default branch, the file and the line. What: the rule's name, the scanner's message, why it matters and how to fix it. Evidence: for a secret, its rule and its masked preview, never its value; for a package, its name, the version found and a link to its advisory or its package page; for a code pattern, its rule and a note that the scanner keeps no copy of the code. History: every event, newest first, with who did it. The breadcrumb's Findings link goes back to the list as it was left, filters and all, or to `/findings` when the finding was opened from a pasted link. An Id no finding has gets a page that says so. Its header has the triage actions, as under Triage below |
| Scan activity | `/scans` | Every scan run, newest first, so you can see the scanner is alive and which runs failed: each run's repository, when it started, its status and how long it took, 50 runs a page. A failed run has a red, labelled Failed badge; a run still going has Running and no duration yet. A click on a row, or on a repository's name, opens that repository's findings. It only reads |

Repositories, Findings, a finding's page and Scan activity read again every 10 seconds while they are open, so a Running run turns Completed or Failed, a new finding appears, and a finding that a scan resolves or reopens shows its new status, without a reload.

Scan activity's filters, a repository and any of the four statuses, are kept in its address, so a filtered view can be shared or bookmarked. `repo` is the repository's `Repositories.Id`, and `status` is repeated for each status chosen, by name: `Running`, `Completed`, `PartiallyCompleted` or `Failed`. For example, `/scans?repo=3&status=Running&status=Failed` shows repository 3's runs that are Running or Failed. A value the page does not know, such as a repository Id the database does not have or a status that is not one of the four, is ignored. A filter changed on the page rewrites the address in place, so Back leaves the page rather than undoing filters one by one. The page number is not in the address, and a filter change goes back to the first page.

Findings' filters are kept in its address in the same way. `repo` is the repository's `Repositories.Id`; `severity` and `type` are repeated for each one chosen, by name, in the order `Low`, `Medium`, `High`, `Critical` and `Secret`, `Package`, `CodePattern`; `status` is `Open`, `Suppressed`, `Resolved` or `All`, and is left out for Open; and `q` is the search text, left out when it is empty. For example, `/findings?repo=3&severity=High&severity=Critical&type=Secret&status=Suppressed&q=appsettings` shows repository 3's suppressed secrets of High or Critical severity whose file path, message or rule title contains `appsettings`. Names are read ignoring case. A value the page does not know, such as a repository Id the database does not have, a name that is not one of the above or a number where a name belongs, is ignored; a link that gives `status` twice takes the first it knows, and none known means Open. The search is trimmed and cut to its first 200 characters. A filter changed on the page rewrites the address in place, so Back leaves the page rather than undoing filters one by one. The page number is not in the address, and a filter change goes back to the first page.

## Triage

Three actions change a finding. They are the dashboard's only writes to the scan database. Each saves the finding's new state and one event, which shows in the finding's History with who did it.

| Action | Where | Applies to | What it saves |
|---|---|---|---|
| Mark false positive | A dialog, from the Findings grid's Open rows and the header of an Open finding | An Open finding. A false positive whose end date has passed counts as Open | `Status` Suppressed, the reason (required, at most 1000 characters), the day it ends at 00:00 UTC or no end date, and who. A Suppressed event with the reason as its detail. The date starts 14 days ahead, can be no earlier than tomorrow, and blank means indefinitely |
| Mark resolved | The header of an Open finding, with no dialog | An Open finding | `Status` Resolved and `ResolvedUtc` set to now. A Resolved event. A false positive's reason, date and name already on the finding are left as they are |
| Reopen | The header of a Suppressed or Resolved finding, and the Suppressed and Resolved rows of the Findings grid, with no dialog | A Suppressed or Resolved finding | `Status` Open and `ResolvedUtc` emptied. A Reopened event with no detail. A false positive's reason, date and name are kept for reference, as the scanner keeps them when a false positive expires |

The toasts of Mark false positive and Mark resolved have an Undo, there for a few seconds. It reopens the finding from the state just saved, adding a Reopened event rather than erasing the first one, so the History stays a full record. It still saves if the page has been left before it is clicked; if it then saves nothing, because the finding had changed or the save failed, a toast of its own, `Undo not saved`, says so, as the page's bar would have. Reopen's toast has no Undo: mark the finding again.

The name saved in `SuppressedBy` and in each event's `Actor` is the Windows account the dashboard runs under, since there is no sign-in yet. The scanner's own events say `scanner`. Anyone who can reach the app can triage, with no second approver, until sign-in arrives with Easy Auth on App Service (DASH-ADR-001, #97). The decision is [DASH-ADR-004](docs/adr/DASH-ADR-004-triage-in-the-dashboard.md).

Each action is one `UPDATE` that applies only while the finding is still in the state the page showed, in one transaction with its event, so a page up to 10 seconds old never overwrites what a scan has just changed. When the finding has changed, nothing is saved, the page reads it again and a warning says so. When the save fails, an error says so and the error is in the log. Each saved change logs one Information line, such as `Finding 1042 marked resolved by alice`. A button is disabled while its own save runs, so a double click saves once.

A change made here stands until a scan changes the finding by its own rules. The next scan reopens a resolved finding whose code is still there, so Mark resolved is for a finding that has been fixed, taking it off the Open list before the scan confirms it. A false positive with an end date reopens at the first scan after that date, if the finding is still there. A scan can overwrite a change made in the moments it is saving the same finding; both events stay in the History (DASH-ADR-004).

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

## Scan now end to end

To check Scan now against the real queue and scanner, by hand. It needs the steps under "Run locally" done (SQL Server Express with RepoScanner's database, Azurite with both queues), the dashboard running, and RepoScanner's code in its own folder. Locally nothing starts the scanner when a message arrives, so step 5 is run by hand within 2 minutes of the click.

1. Peek at the queue, which changes nothing. It should be empty, or hold only messages that are not this check's:

   ```powershell
   az storage message peek --queue-name scan-ondemand --num-messages 32 --connection-string "UseDevelopmentStorage=true"
   ```

2. Open `/repositories`. There is one row per row of the scan database's `Repositories` table, with last scans and open findings that match SSMS. Two repositories with the same name are told apart by the project and the first 8 characters of the Azure DevOps ID under the name, as `Kudos Wall · 36c582af`.
3. Click Scan now on a repository. The toast `Scan requested for {name}` shows, the row reads Requested, and the dashboard logs `Queued {project}/{repository} with correlation {id} for Scan now`. Note the correlation ID.
4. Peek again. There is one message of plain JSON with that correlation ID and the row's Azure DevOps ID as `repositoryId`.
5. Within 2 minutes, run the scanner on `scan-ondemand`, from the RepoScanner folder. It needs its own user environment variables set, as in RepoScanner's README:

   ```powershell
   $env:Scanner__Queue__Name = "scan-ondemand"
   dotnet run --project src/RepoScanner.Scanner
   ```

   Within 10 seconds of its scan run starting, the row shows Running with the button disabled (a short scan can finish between two re-reads, and then the row goes straight from Requested to its result). When the scan finishes, the row shows the result and the button is enabled.
6. Find the run in the database. It returns one row, `OnDemand`, `Completed` or `PartiallyCompleted`:

   ```powershell
   sqlcmd -S .\SQLEXPRESS -E -C -d RepoScanner -h -1 -W -s "|" -Q "SET NOCOUNT ON; SELECT s.CorrelationId, r.Name, s.TriggerType, s.Status FROM ScanRuns s JOIN Repositories r ON r.Id = s.RepositoryId WHERE s.CorrelationId = '<id>'"
   ```

7. The scanner's log lines for that scan carry the same correlation ID as step 3's line. Locally the scanner logs text, so find the ID in its line `Message ... correlation <id>`. In Azure the same join is a query on the `CorrelationId` property in Log Analytics.
8. Click Scan now again and do not run the scanner. After 2 minutes the row goes back to the database's state, the button comes back, and an info bar says `The scan of {name} hasn't started yet.` The message is still on the queue: run the scanner to clear it.
9. Stop Azurite and click Scan now. Within about 15 seconds the row's button comes back, an error bar says `Couldn't send the scan request. The error is in the log.`, and the log holds one Error line, `Scan request for {project}/{repository} was not sent to scan-ondemand within 15 seconds: the queue could not be reached`.

## Triage end to end

To check that the dashboard's three actions and the scanner's reconciliation work together, by hand. It needs what "Scan now end to end" needs: the steps under "Run locally" done, Azurite running with both queues, the dashboard running, and RepoScanner's code in its own folder so the scanner can run on `scan-ondemand` (step 5 there, within 2 minutes of each Scan now). **It writes to the scan database**, through the dashboard's buttons and with one `UPDATE` in step 3, so use a repository Scan now can scan, not a local-folder row (project `Local`), and one whose findings a scan finds again: `victim-repo` with Azure DevOps ID `a94e21f6-...` (id 1). Its secrets and code patterns are found again by every scan, whereas a package finding depends on what nuget.org lists that day.

Open `/findings?repo=1` and note the Ids of three Open findings from their links (`/findings/{id}`), a secret or a code pattern each: A for steps 1 to 3, B for step 4 and C for step 5. After each step, run this for the finding that step is about, with its Id in place of `<id>`. It reads only:

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -d RepoScanner -W -s "|" -Q "SET NOCOUNT ON; SELECT Id, Status, SuppressedUntilUtc, SuppressedBy, SuppressionReason, ResolvedUtc FROM Findings WHERE Id = <id>; SELECT EventType, OccurredUtc, Actor, Detail FROM FindingEvents WHERE FindingId = <id> ORDER BY Id"
```

1. Mark A false positive with an end date: click Mark false positive on its row, type a reason, keep the date the dialog starts with (14 days ahead) and click Confirm. The dialog closes, the row leaves the Open list, the toast `Marked false positive` shows with the finding's name and Undo, and the log holds `Finding {id} marked false positive by {name}`. The query shows `Suppressed`, the reason, the date at 00:00 UTC, your Windows account name as `SuppressedBy` and no `ResolvedUtc`, then a second event, `Suppressed`, by that name with the reason as its detail, after the scanner's `Detected`.
2. On `/repositories`, click Scan now on the repository and run the scanner. Its scan run line says `14 found, 0 new, 0 reopened, 0 resolved, 0 suppressions expired`. The query for A shows no change: still `Suppressed`, with no new event, since the scan found it again and the date has not come.
3. Move A's end date into the past, which the dashboard has no button for. It prints `(1 rows affected)`:

   ```powershell
   sqlcmd -S .\SQLEXPRESS -E -C -d RepoScanner -W -s "|" -Q "UPDATE Findings SET SuppressedUntilUtc = DATEADD(day, -1, SYSUTCDATETIME()) WHERE Id = <id>"
   ```

   Before any scan, `/findings?repo=1` shows A as Open again, since a false positive whose end date has passed counts as Open, and its page says `Marked false positive by {name} until {date}, which has passed, so it counts as open. The next scan marks it Open.` The query still says `Suppressed`. Scan now and run the scanner: its scan run line says `1 suppressions expired`, and the query shows `Open` with the reason, date and name kept for reference, and a third event, `SuppressionExpired`, by `scanner`. The page's History reads `False positive expired`, and the bar is gone.
4. Open B's page and click Mark resolved. The page shows Resolved with its bar, `Marked resolved by {name} on {date}. The next scan reopens it if the code is still there.`, and Reopen; the toast `Marked resolved` shows with Undo. The query shows `Resolved` with `ResolvedUtc` set and a `Resolved` event by that name with no detail. While it is Resolved, `/findings?status=Resolved` lists it with a Resolved badge and a Reopen button. Scan now and run the scanner: the scan run line says `1 reopened`. The query shows `Open` with `ResolvedUtc` empty and a `Reopened` event by `scanner`, and the page's History reads `Reopened: found again`, since B's code is still there.
5. Mark C false positive in the same way, then click Reopen on its row in `/findings?status=Suppressed`, or on its page. The toast `Reopened` shows, with no Undo. The query shows `Open`, and a `Reopened` event by your name with no detail after the `Suppressed` one. To try Undo, mark a finding false positive and click Undo in the toast within a few seconds: it reopens the finding the same way, with a second event, and the first stays in the History.
6. On `/repositories`, each repository's open counts, such as `2 Critical · 8 High · 3 Medium · 1 Low`, are the same as the severities of its rows on `/findings?repo={id}`, which show `{n} findings, filtered from {total}`, and as the database's. While A, B or C was Suppressed or Resolved, the repository's counts were one lower for it, and a false positive past its date counted as Open before any scan.

All three findings end Open again, with the events of steps 1 to 5 added to their History and A's and C's reasons and dates still on the finding. While a finding is Suppressed or Resolved, `/findings` at 1440 px and at 1024 px holds its 8 columns without the page scrolling sideways, and at 1024 px only the grid's own box scrolls.

## Known limitations

- A new repository can be scanned on demand only after its first nightly scan, which writes its `Repositories` row.
- A repository renamed in Azure DevOps keeps its old name in its row until the next nightly scan, so a Scan now before then fails the clone.
- After a crash, a run stays Running and the button disabled for about 65 minutes, until the scanner takes it over. Scan activity shows it Running, with no duration, until then.
- On Scan activity's second page or later, each new run moves the rows down by one, so a row can slip onto the next page between re-reads.
- Requested is seen only by the person who clicked, and a reload loses it.
- Locally nothing starts the scanner when a message arrives: it is run by hand, so Requested gives up unless it is started within 2 minutes.
- A change made on a finding in the second or so while a scan saves the same repository's findings can be overwritten by the scan. Both events stay in the History (DASH-ADR-004).
- A finding marked resolved by hand comes back on the next scan if its code is still there.
- Moving or renaming a file gives new findings, and their false positives do not follow (RepoScanner ADR-024).
- Rule titles, and each rule's "why it matters" and "how to fix" text, are the dashboard's own copy, in `src/Dashboard/Data/FindingRules.cs`. A rule the scanner adds later shows its id until that copy is updated.
- Every RepoScanner migration stops the dashboard until `ScanDatabaseSchema.ExpectedMigration` is updated, even one that touches nothing the dashboard reads. This is deliberate: someone checks the copy each time.
- The two copies of the data model, RepoScanner's and the dashboard's, are tied together only by that check.
- Locally the dashboard connects to SQL Server as you, with your rights. RepoScanner ADR-008's read and write only identity applies in Azure, as `id-dashboard`. The code never changes the schema.
- Anyone who can reach the app can use it, and can change findings with Mark false positive, Mark resolved and Reopen: there is no sign-in until Easy Auth on App Service (DASH-ADR-001, DASH-ADR-004). Locally it listens on `localhost` only.
- On a browser's first visit, Fluent's own colours can show until the browser connects and the theme is applied; later visits load in the theme.
