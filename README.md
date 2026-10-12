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
