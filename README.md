# Dashboard

The Code Repo Analysis Dashboard: the Blazor Server app where Blacklight's developers see what RepoScanner found in their Azure DevOps repositories and ask for a scan. It reads the scan database RepoScanner writes and, from Issue 2, sends Scan now requests to `scan-ondemand`. The decisions behind it are in [docs/adr](docs/adr/README.md), and each Issue's design is in [docs/design](docs/design).

```
[Browser] --SignalR--> [Dashboard: Blazor Server] --reads--> [SQL Server: RepoScanner database]
                                 |                                     ^
                                 | (Issue 2: Scan now)                 | writes
                                 +--> [scan-ondemand queue] --> [Scanner]
```

## Build and test

Needs the .NET 10 SDK: 10.0.401, or a later feature band, as `global.json` sets.

```
dotnet build Dashboard.sln
dotnet test Dashboard.sln
```

`dotnet test` fails when line coverage of the `Dashboard` project drops below 80%. This release has no pipeline (RepoScanner ADR-029), so run it before completing a pull request. In an interactive terminal, add `--tl:off` to see the coverage table. The tests need no network beyond this machine: component tests render the pages with bUnit, and one test starts the app on a free local port and asks it for its home page.

## Settings

Each group of settings is checked when the app starts (RepoScanner ADR-022). A missing or wrong value stops it with one line and exit code 2, before anything is served.

| Setting | Required | Notes |
|---|---|---|
| `Dashboard:Logging:Format` | No | `Text` or `Json`, in any case. Not set: text in `Development`, one JSON object per line everywhere else (RepoScanner ADR-028) |

`dotnet run` starts the app in `Development`, from `src/Dashboard/Properties/launchSettings.json`, and prints the address to open: `Now listening on: http://localhost:5196`.

## Start-up checks and exit codes

| Exit code | Meaning |
|---|---|
| 0 | The app served until it was stopped |
| 1 | Something unexpected went wrong; the last line, `Dashboard failed`, has the full error |
| 2 | A setting is missing or wrong; the app did not start |

A wrong setting gives one line and no stack trace, naming what to fix. For example, `dotnet run --project src/Dashboard -- --Dashboard:Logging:Format Xml` prints:

```
[13:28:39 FTL] Dashboard.Program: Invalid configuration, dashboard not started: ["DataAnnotation validation failed for 'LoggingOptions' members: 'Format' with the error: 'Dashboard:Logging:Format must be Text or Json'."]
```

and exits with code 2.
