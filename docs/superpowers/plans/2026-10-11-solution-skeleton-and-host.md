# Issue 1: Solution skeleton and host, implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Blazor Server app that starts on this machine, checks its settings and the scan database's schema, and shows a Fluent UI home page with the number of repositories RepoScanner has scanned. Task 1 (#93) records the decisions in DASH-ADR-001; Task 2 (#94) builds the solution, the Fluent layout and the test project; Task 3 (#95) adds the enqueuer's start-up shape, Serilog and exit codes; Task 4 (#96) wires in the scan database, the schema check, the queue client and the home page's count.

**Architecture:** `Program.RunAsync` builds a `WebApplication` from `CreateBuilder`, then, in this order, validates the settings (`IStartupValidator`), checks the newest migration (`SchemaCheck`), maps the pipeline (`MapPipeline`) and serves until stopped. Pages read through `IRepositoryQueries`, which asks `IDbContextFactory<DashboardDbContext>` for a short-lived, read-only context per call. The dashboard's `DashboardDbContext` is its own copy of the two tables it reads; RepoScanner owns the schema. Logging and settings follow the enqueuer's code, with `Dashboard:` for `Enqueuer:`.

**Tech Stack:** .NET 10 (SDK 10.0.401), Blazor Web App with Interactive Server, Fluent UI Blazor 5.0.0, EF Core 10.0.12 (SQL Server; SQLite in tests), Azure.Storage.Queues 12.27.1, Azure.Identity 1.21.0, Serilog 10.0.0 with `Serilog.Formatting.Compact` 3.0.0, NUnit 4, bUnit 2.11.3, coverlet.msbuild.

**Spec:** [docs/design/2026-10-11-solution-skeleton-and-host.md](../../design/2026-10-11-solution-skeleton-and-host.md), committed as `188965e` (#92). Read its Decisions, Data access, Start-up checks, The home page, Settings, Local setup and Testing before starting; this plan argues from it.

**Scope:** #93 (Task 1), #94 (Task 2), #95 (Task 3) and #96 (Task 4). After Task 4, the whole branch gets one fresh review, then superpowers:finishing-a-development-branch.

## Global Constraints

- Branch: `feature/92-solution-skeleton-and-host` (already created from `develop`, with the design committed).
- **Commits:** one per board task, only after the user has reviewed that task's diff. The message starts `This commit` and ends with the task number, such as `#94`. It never mentions Claude, Opus or any AI tool: no `Co-Authored-By` line. Add files by name, never `git add -A`, so `.superpowers/` is never committed before Task 2 ignores it. Push and open a pull request only when the user asks.
- **Board:** set the task to Doing when it starts and to Done when its commit is made: `az boards work-item update --org https://dev.azure.com/Blacklight-Internal --id <93|94|95|96> --state <Doing|Done>`.
- **Code conventions (RepoScanner ADR-021, as in the enqueuer):** classes `sealed` or `static`, options as `sealed record`; explicit types, no `var`; block bodies, no expression bodies; `using (...) { }` blocks; `ImplicitUsings` is off, so every C# file lists its usings; block-scoped namespaces; no top-level statements; a comment giving the reason for each non-obvious line, citing the Issue 1 design by decision number. Tests: NUnit, `Method_Condition_Result` names, `Assert.EnterMultipleScope()` for several asserts. NUnit.Analyzers runs with warnings as errors, so never assert on a `const`.
- **Namespaces:** `Dashboard`, `Dashboard.Components`, `Dashboard.Configuration`, `Dashboard.Data`, `Dashboard.Logging`, `Dashboard.Queue`; tests in `Dashboard.Tests` and the same sub-namespaces.
- **Exact values:**
  - Header text `Code Repo Analysis`; nav link `Home` to `/`; Home's heading `Home`; page title `Code Repo Analysis`.
  - Fluent stylesheet: `_content/Microsoft.FluentUI.AspNetCore.Components/Microsoft.FluentUI.AspNetCore.Components.bundle.scp.css`.
  - Settings sections `Dashboard:Logging`, `Dashboard:Database`, `Dashboard:Queue`, with the spec's Settings table.
  - `ScanDatabaseSchema.ExpectedMigration` = `20260924190222_InitialCreate`.
  - Exit codes: `Success` 0, `Failure` 1, `InvalidConfiguration` 2.
  - Fatal lines: `Invalid configuration, dashboard not started: {ValidationFailures}` (2), `Scan database unreachable, dashboard not started: {Problem}` (1), `Scan database schema does not match, dashboard not started: {Problem}` (1), `Dashboard failed` with the exception (1).
- **Secrets:** the database connection string uses Windows authentication locally and holds no password, but is still read from the user's environment and never written to a committed file (RepoScanner ADR-007). A manual run reads it into that one process: `$env:Dashboard__Database__ConnectionString = [Environment]::GetEnvironmentVariable("Dashboard__Database__ConnectionString", "User")`. Never set a user environment variable yourself: ask the user to run the README's `setx`.
- Workspace for logs and results, git-ignored from Task 2: `.superpowers/sdd/2026-10-11-solution-skeleton-and-host/`.
- No em dash (U+2014) in any file. British English.
- From Task 2, `dotnet build Dashboard.sln` has zero warnings and `dotnet test Dashboard.sln` passes with the 80% line coverage gate at the end of each task. Filtered runs add `-p:CollectCoverage=false`. `dotnet test` needs no SQL Server, no Azurite and no network beyond `127.0.0.1`.

## Review Focus

Inputs the spec implies but does not test by name, most likely to bite first. Each has its test in the task named.

1. **`dotnet run` sets `ASPNETCORE_ENVIRONMENT`, not `DOTNET_ENVIRONMENT`** (Task 3). `launchSettings.json` gives Development through `ASPNETCORE_ENVIRONMENT`, so the start-up logger must read it too, or a local run's Fatal line comes out as JSON while the host writes text: `ConsoleLogFormatTests.IsJsonBeforeTheHost_WithAspNetCoreEnvironmentDevelopment_IsText`.
2. **A connection string with a password** (Task 4), as Azure SQL with SQL authentication would have: no settings failure and no Fatal line ever contains it. `DatabaseOptionsTests.Validate_WhenInvalid_NeverNamesThePassword` and `SqlMigrationHistoryTests.GetNewestMigrationAsync_WhenUnreachable_NamesServerAndDatabaseButNotThePassword`, with `Password=Secret-0001`.
3. **The connection string as Azure's portal writes it** (Task 4): `Data Source=tcp:<server>.database.windows.net,1433;Initial Catalog=RepoScanner;Authentication=Active Directory Managed Identity` is valid, and names the server and database exactly: `DatabaseOptionsTests.ServerAndDatabaseName_WithAzureStyleKeywords_ReadBackExactly`.
4. **More than one migration, stored out of order** (Task 4): once RepoScanner adds a migration, the newest by ID is the one compared, whatever order the rows were written in: `SqlMigrationHistoryTests.GetNewestMigrationAsync_WithRowsOutOfOrder_ReturnsTheNewestById`.
5. **The database comes back after a failure** (Task 4): the home page shows the error bar once, and reloading reads again rather than keeping the error: `HomeTests.Render_AfterAFailedRead_ReadsAgain`.

---

### Task 1: DASH-ADR-001 (#93)

**Files:**
- Create: `docs/adr/DASH-ADR-001-own-repository-and-own-copy-of-the-data-model.md`, `docs/adr/README.md`

**Interfaces:**
- Consumes: the spec's decisions 1 to 3, 6, 10, 15 and 17; the layout of the enqueuer's `docs/adr/ENQ-ADR-001-own-repository-and-own-copy-of-the-scan-request.md` and `docs/adr/README.md`.
- Produces: the ADR index, which Task 2 adds DASH-ADR-002 to.

- [ ] **Step 1: Set #93 to Doing**

- [ ] **Step 2: Write DASH-ADR-001**

Title `# DASH-ADR-001: The dashboard has its own repository and its own copy of the data model`; Status Accepted; Date 2026-10-11; Source "Agreed 2026-10-02 for dashboard Issue 1 (#92); repository created 2026-10-11 and decisions settled in the design discussion, task #93". Context, Decision and Consequences, in ENQ-ADR-001's style, linking RepoScanner ADRs with the `https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/<file>&version=GBdevelop` form. The Decision covers, each as a bold-led paragraph:

- **Its own repository**, `Dashboard`, with `main` and `develop` from the one-line README, `develop` the default.
- **Its own copy of the data model**: only the tables and columns it reads, never migrations; why not `RepoScanner.Data` (no feed or pipeline to publish a package, RepoScanner ADR-029; a project reference ties the build to a sibling clone).
- **Kept in step by a start-up check** on the newest `__EFMigrationsHistory` row against `ScanDatabaseSchema.ExpectedMigration`, stopping with exit 1 and one line.
- **No sign-in while it runs locally**; Entra through App Service Easy Auth when deployed (RepoScanner ADR-003), with whole tenant or one group decided then.
- **Its pipeline** is Issue 3 (#99), out of scope in this release (RepoScanner ADR-029).
- **Branches and pull requests** follow RepoScanner ADR-020 as amended by ADR-029, as ENQ-ADR-001 states them; commit messages start "This commit" and end with the task's `#<id>`.
- **ADRs are numbered DASH-ADR-001 onwards**; RepoScanner's ADR-001 to ADR-019 apply; RepoScanner ADR-021, ADR-022 and ADR-028 are followed too.

Consequences: two copies of the model, tied only by the check; every RepoScanner migration needs the dashboard's copy checked and the constant updated; build settings and package versions copied, not kept in step; tests run by hand before each pull request.

- [ ] **Step 3: Write the ADR index**

`docs/adr/README.md` as the enqueuer's, with DASH- for ENQ-, one row for DASH-ADR-001, and "The next new ADR is **DASH-ADR-002**."

- [ ] **Step 4: Check**

Run: `Select-String -Path docs/adr/*.md -Pattern ([char]0x2014)` and open each RepoScanner link once.
Expected: no match; every link opens its ADR.

- [ ] **Step 5: Review, commit, Done**

After the user's review: `git add docs/adr/README.md docs/adr/DASH-ADR-001-own-repository-and-own-copy-of-the-data-model.md`, then a commit starting `This commit adds DASH-ADR-001:` that names each decision and ends `#93`. Set #93 to Done.

---

### Task 2: Solution, Fluent layout and test project (#94)

**Files:**
- Create: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `.gitignore`, `Dashboard.sln`
- Create: `src/Dashboard/` from the template: `Dashboard.csproj`, `Program.cs`, `Components/App.razor`, `Components/Routes.razor`, `Components/_Imports.razor`, `Components/Layout/MainLayout.razor`, `Components/Pages/Home.razor`, `appsettings.json`, `appsettings.Development.json`, `Properties/launchSettings.json`, `wwwroot/`
- Create: `tests/Dashboard.Tests/Dashboard.Tests.csproj`, `tests/Dashboard.Tests/HomePageProbe.cs` (test helper)
- Test: `tests/Dashboard.Tests/ProgramTests.cs`, `tests/Dashboard.Tests/Components/MainLayoutTests.cs`, `tests/Dashboard.Tests/Components/HomeTests.cs`
- Create: `docs/adr/DASH-ADR-002-fluent-ui-blazor.md`; Modify: `docs/adr/README.md`, `README.md`

**Interfaces:**
- Consumes: nothing from Task 1 but the ADR index.
- Produces, for Tasks 3 and 4:
  - `Dashboard.Program`, `public static class`: `public static async Task Main(string[] args)`, calling `RunAsync(args, configureServices: null, CancellationToken.None)`; `internal static async Task RunAsync(string[] args, Action<IServiceCollection>? configureServices, CancellationToken shutdown)`, which builds from `CreateBuilder`, invokes `configureServices`, builds, calls `MapPipeline`, then `await app.RunAsync(shutdown)` (the `IHost` extension); `public static WebApplicationBuilder CreateBuilder(string[] args)`; `public static void MapPipeline(WebApplication app)`.
  - `CreateBuilder` uses `new WebApplicationOptions { Args = args, ApplicationName = typeof(Program).Assembly.GetName().Name, ContentRootPath = AppContext.BaseDirectory }`: the name keeps static assets and settings Dashboard's under the test runner, and the content root finds `appsettings` files wherever the app starts, as the enqueuer's does.
  - Test helper `Dashboard.Tests.HomePageProbe`, `internal sealed class : IHostedService`, with `public static void Register(IServiceCollection services, ProbeResult result)`: once the application has started, it GETs `/` from the server's first address, stores `StatusCode` and `Body` in the `ProbeResult`, then stops the application. `ProbeResult`, `internal sealed class` in the same file: `public HttpStatusCode? StatusCode { get; set; }`, `public string Body { get; set; } = string.Empty`.
  - `ProgramTests.ValidArgs`: `--environment Test` and `--urls http://127.0.0.1:0`, extended by later tasks with each new setting.

- [ ] **Step 1: Set #94 to Doing**

- [ ] **Step 2: Copy the repository-wide files**

From the enqueuer: `Directory.Build.props` and `.editorconfig` unchanged; `.gitignore` with `.superpowers/` added under a comment saying it holds design mockups and session working files. From RepoScanner: `global.json` (SDK `10.0.401`, `latestFeature`). `Directory.Packages.props`: the enqueuer's header comment reworded for the dashboard ("copied from the enqueuer's on <date>, not kept in step, DASH-ADR-001"), Central Package Management on, and only the packages this task uses: `Microsoft.FluentUI.AspNetCore.Components` 5.0.0 (comment: the UI library, DASH-ADR-002); the enqueuer's testing group without `Microsoft.Extensions.Diagnostics.Testing` and `Microsoft.Extensions.TimeProvider.Testing`; `bunit` 2.11.3 (comment: renders Razor components in a test, design decision 18).

- [ ] **Step 3: Create the projects and solution**

```powershell
dotnet new blazor --interactivity Server --all-interactive --empty -n Dashboard -o src/Dashboard
dotnet new sln --format sln -n Dashboard
dotnet sln Dashboard.sln add src/Dashboard/Dashboard.csproj
```

`--format sln` because .NET 10 makes `.slnx` by default and the design names `Dashboard.sln`. Write `tests/Dashboard.Tests/Dashboard.Tests.csproj` as the enqueuer's test project, referencing `..\..\src\Dashboard\Dashboard.csproj`, without the two testing packages left out above, with `bunit`; then `dotnet sln Dashboard.sln add tests/Dashboard.Tests/Dashboard.Tests.csproj`. In `Dashboard.csproj`: remove the properties `Directory.Build.props` sets; reference Fluent UI with a comment; `InternalsVisibleTo` `Dashboard.Tests`; `appsettings.Development.json` with `CopyToPublishDirectory="Never"`, as the enqueuer.

- [ ] **Step 4: Write the failing tests**

`ProgramTests.RunAsync_WhenStarted_ServesTheFluentHomePage`: run `Program.RunAsync(ValidArgs, services => HomePageProbe.Register(services, result), token)` with a 30-second timeout token, then:

```csharp
Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK));
Assert.That(result.Body, Does.Contain("Code Repo Analysis"));
Assert.That(result.Body, Does.Contain("Microsoft.FluentUI.AspNetCore.Components.bundle.scp.css"));
Assert.That(result.Body, Does.Not.Contain("bootstrap"));
```

bUnit test classes do not inherit `BunitContext`; each test creates `using (BunitContext context = new BunitContext())`, calls `context.Services.AddFluentUIComponents()` and sets `context.JSInterop.Mode = JSRuntimeMode.Loose`, then `context.Render<T>(...)` (bUnit 2 names; v1's `TestContext` and `RenderComponent` are gone).

- `MainLayoutTests.Render_ShowsTheHeaderAndTheHomeLink`: rendered with `Body` set to a fragment writing `body text`; the markup contains `Code Repo Analysis` and `body text`, and has an `a` element with `href="/"` whose text is `Home`.
- `HomeTests.Render_ShowsTheHeading`: an `h1` whose text is `Home`.

- [ ] **Step 5: Run them to see them fail**

Run: `dotnet test Dashboard.sln -p:CollectCoverage=false`
Expected: FAIL. The template's page has no Fluent stylesheet, header or `Home` heading, and `Program` is the template's top-level statements, which IDE0211 refuses as a warning, so the build may fail first.

- [ ] **Step 6: Implement**

- `Program.cs` as the Interfaces block says. `CreateBuilder` registers `AddRazorComponents().AddInteractiveServerComponents()` and `AddFluentUIComponents()`. `MapPipeline` holds the template's middleware and endpoints unchanged (`UseExceptionHandler` and `UseHsts` outside Development, `UseHttpsRedirection`, `UseAntiforgery`, `MapStaticAssets`, `MapRazorComponents<App>().AddInteractiveServerRenderMode()`, and any status-code page the template adds).
- `App.razor`: the Fluent stylesheet link in `<head>`; no Bootstrap link. Delete `wwwroot/lib/bootstrap` if the template made it. `_Imports.razor`: `@using Microsoft.FluentUI.AspNetCore.Components`.
- `MainLayout.razor`: Fluent v5's layout, header and navigation components (v5.fluentui-blazor.net, Layout and Nav), the header reading `Code Repo Analysis`, one nav link `Home` to `/`, then `@Body`, then `<FluentProviders />` last. The tests pin text and link, not component names.
- `Home.razor`: `@page "/"`, `<PageTitle>Code Repo Analysis</PageTitle>`, `<h1>Home</h1>`.

`MapStaticAssets` reads `Dashboard.staticwebassets.endpoints.json` from the content root. If the probe test fails because the file is not in the test's `bin`, copy it there from `src/Dashboard/bin/$(Configuration)/$(TargetFramework)/` with a `None` item in `Dashboard.Tests.csproj`, commented with the reason.

- [ ] **Step 7: Run the tests**

Run: `dotnet build Dashboard.sln` then `dotnet test Dashboard.sln`
Expected: 0 warnings; 3 tests pass; line coverage of `Dashboard` at least 80%.

- [ ] **Step 8: See it in a browser**

Run `dotnet run --project src/Dashboard` and open its `https://localhost` address in the Browser pane.
Expected: Fluent's header reading Code Repo Analysis, the Home link and heading, as mockup B in the design discussion. Stop it with Ctrl+C.

- [ ] **Step 9: DASH-ADR-002 and the README**

`DASH-ADR-002: Fluent UI Blazor for the dashboard's components`: chosen from mockups against the template's Bootstrap and MudBlazor; Microsoft's library, looking like Microsoft 365, D365 and model-driven Power Apps; version 5.0.0 rather than 4.14.5 (spec decision 21), with the fallback to 4.14.5 recorded if v5 had to be given up; Consequences: one more package to keep up to date, v5's documentation is at v5.fluentui-blazor.net. Add its row to the index; the next ADR is DASH-ADR-003. `README.md`: `# Dashboard`, one paragraph and the diagram from the design's Purpose, then "Build and test" with `dotnet build Dashboard.sln`, `dotnet test Dashboard.sln` and the 80% gate, as the enqueuer's README words it.

- [ ] **Step 10: Review, commit, Done**

After the user's review, add the files by name and commit, starting `This commit adds the solution, the Dashboard Blazor Server app and its test project` and naming the build settings, Fluent UI Blazor 5.0.0 and its layout, bUnit, DASH-ADR-002 and the README, ending `#94`. Set #94 to Done.

---

### Task 3: Start-up, Serilog and exit codes (#95)

**Files:**
- Modify: `Directory.Packages.props`, `src/Dashboard/Dashboard.csproj`, `src/Dashboard/Program.cs`, `README.md`
- Create: `src/Dashboard/ExitCodes.cs`, `src/Dashboard/Configuration/LoggingOptions.cs`, `src/Dashboard/Logging/ConsoleLogFormat.cs`
- Create: `tests/Dashboard.Tests/LogLines.cs` (test helper, copied from the enqueuer's)
- Test: `tests/Dashboard.Tests/Configuration/LoggingOptionsTests.cs`, `tests/Dashboard.Tests/Logging/ConsoleLogFormatTests.cs` (new); `tests/Dashboard.Tests/ProgramTests.cs` (modified)

**Interfaces:**
- Consumes: `Program.CreateBuilder`, `Program.MapPipeline`, `HomePageProbe` from Task 2.
- Produces, for Task 4:
  - `Program.Main` now returns `Task<int>`; `internal static async Task<int> RunAsync(string[] args, Action<IServiceCollection>? configureServices, CancellationToken shutdown)`.
  - The order inside `RunAsync`: start-up logger; `CreateBuilder`; `configureServices`; `Build()`; `app.Services.GetRequiredService<IStartupValidator>().Validate()`; log `Dashboard starting in {EnvironmentName}`; `MapPipeline`; `await app.RunAsync(shutdown)`; return `ExitCodes.Success`. Task 4 inserts the schema check after `Validate()`.
  - Catches, each logging one Fatal line through the start-up logger and returning its code: `OptionsValidationException`, and an `AggregateException` whose inner exceptions are all `OptionsValidationException`, both as `Invalid configuration, dashboard not started: {ValidationFailures}` (2); any other `Exception` as `Dashboard failed` with the exception (1). `finally`: `await Log.CloseAndFlushAsync()`.
  - `Dashboard.ExitCodes`, `public static class`: `Success = 0`, `Failure = 1`, `InvalidConfiguration = 2`, each commented for a web app (the app stops; App Service restarts it).
  - `Dashboard.Configuration.LoggingOptions`, `public sealed record`: `SectionName = "Dashboard:Logging"`; `string? Format` with `[RegularExpression("^(?i:text|json)$", ErrorMessage = "Dashboard:Logging:Format must be Text or Json")]`.
  - `Dashboard.Logging.ConsoleLogFormat`, `public static class`: `SettingName`, `IsJson(string? setting, string environmentName)` and `IsJsonBeforeTheHost(string[] args)`, copied from the enqueuer's. One change: before the host, the environment is the command line's `environment`, else `ASPNETCORE_ENVIRONMENT`, else `DOTNET_ENVIRONMENT`, else Production, the order a `WebApplicationBuilder` reads them in.
  - `LogLines` as the enqueuer's: `Read`, `Level`, `Message`, `Value`, `Strings`.

- [ ] **Step 1: Set #95 to Doing**

- [ ] **Step 2: Add the packages**

`Serilog.Extensions.Hosting` 10.0.0, `Serilog.Sinks.Console` 6.1.1 and `Serilog.Formatting.Compact` 3.0.0 in a Logging group, copied at the enqueuer's versions; their references in `Dashboard.csproj` with the enqueuer's comments. `Microsoft.Extensions.Options.DataAnnotations` comes with ASP.NET Core's shared framework: no package.

Run: `dotnet build Dashboard.sln` then `dotnet list package --vulnerable --include-transitive`
Expected: 0 warnings; no vulnerable packages.

- [ ] **Step 3: Copy the helper and write the failing tests**

`LogLines.cs` copied from the enqueuer's tests, namespace changed. `LoggingOptionsTests` and `ConsoleLogFormatTests` copied from the enqueuer's with `Dashboard:` for `Enqueuer:`, plus:

- `ConsoleLogFormatTests.IsJsonBeforeTheHost_WithAspNetCoreEnvironmentDevelopment_IsText`: `ASPNETCORE_ENVIRONMENT=Development`, `DOTNET_ENVIRONMENT` unset, no arguments: `false`. Each test restores both variables in `finally`.
- `ConsoleLogFormatTests.IsJsonBeforeTheHost_WithBothEnvironmentVariables_AspNetCoreWins`: `ASPNETCORE_ENVIRONMENT=Development`, `DOTNET_ENVIRONMENT=Production`: `false`.

In `ProgramTests`, with the enqueuer's `CaptureConsoleAsync` and `NonEmptyLines`:

- `RunAsync_WithAWrongLogFormat_WritesOneLineAndReturnsTwo`: `ValidArgs` plus `--Dashboard:Logging:Format Xml`. Exit code 2; exactly one line; it is Fatal, its message starts `Invalid configuration, dashboard not started` and contains `Dashboard:Logging:Format must be Text or Json`; the output has no `   at `.
- `RunAsync_WhenStarted_ServesTheFluentHomePage` (from Task 2) now also asserts exit code 0.
- `RunAsync_OutsideDevelopment_WritesEveryLineAsJson`: the probe run in `Test`; `LogLines.Read` accepts every line; one line's message is `Dashboard starting in Test`.
- `RunAsync_InDevelopment_WritesText`: the probe run with `--environment Development`; no line starts with `{`; one line contains `Dashboard starting in Development`.
- `RunAsync_WhenStarted_LogsTheAddressItListensOn`: a line contains `Now listening on: http://127.0.0.1:`. This pins `Microsoft.Hosting.Lifetime` at Information, so a person running it locally sees the address to open.

- [ ] **Step 4: Run them to see them fail**

Run: `dotnet test Dashboard.sln -p:CollectCoverage=false`
Expected: FAIL: the new types do not exist.

- [ ] **Step 5: Implement**

The Interfaces block's types; `RunAsync` as described. The start-up logger and the host's logger as the enqueuer's `Program`, with `ConsoleOutputTemplate` copied, `preserveStaticLogger: true`, `Enrich.FromLogContext()`, Information as the minimum, and these overrides: `Microsoft` Warning; `Microsoft.Hosting.Lifetime` Information (the listening address, Step 3); `Microsoft.Extensions.Hosting` Fatal (the host's own start-up failure, which `RunAsync` already logs once). `LoggingOptions` registered with `Bind`, `ValidateDataAnnotations` and `ValidateOnStart` in `CreateBuilder`.

- [ ] **Step 6: Run the tests**

Run: `dotnet build Dashboard.sln` then `dotnet test Dashboard.sln`
Expected: 0 warnings; every test passes; coverage at least 80%.

- [ ] **Step 7: README**

"Settings", with the `Dashboard:Logging:Format` row of the design's table; "Start-up checks and exit codes", with exit code 2 and its line, from a real run with a wrong format: `dotnet run --project src/Dashboard -- --Dashboard:Logging:Format Xml`.

- [ ] **Step 8: Review, commit, Done**

After the user's review, add the files by name and commit, starting `This commit runs the dashboard through Program.RunAsync` and naming the start-up order, Serilog with text in Development and JSON elsewhere, `Dashboard:Logging:Format`, exit codes 0, 1 and 2, the listening address and the README, ending `#95`. Set #95 to Done.

---

### Task 4: The scan database, the schema check, the queue and the home page (#96)

**Files:**
- Modify: `Directory.Packages.props`, `src/Dashboard/Dashboard.csproj`, `src/Dashboard/Program.cs`, `src/Dashboard/appsettings.json`, `src/Dashboard/appsettings.Development.json`, `src/Dashboard/Components/Pages/Home.razor`, `README.md`, `docs/design/2026-10-11-solution-skeleton-and-host.md`
- Create: `src/Dashboard/Configuration/DatabaseOptions.cs`, `src/Dashboard/Configuration/QueueOptions.cs`, `src/Dashboard/Queue/QueueClients.cs`
- Create in `src/Dashboard/Data/`: `DashboardDbContext.cs`, `Repository.cs`, `ScanRun.cs`, `ScanRunStatus.cs`, `IRepositoryQueries.cs`, `RepositoryQueries.cs`, `ScanDatabaseSchema.cs`, `IMigrationHistory.cs`, `SqlMigrationHistory.cs`, `SchemaCheck.cs`, `ScanDatabaseUnavailableException.cs`, `ScanDatabaseSchemaException.cs`
- Create (test helpers): `tests/Dashboard.Tests/Data/SqliteTestDatabase.cs`, `tests/Dashboard.Tests/Data/FakeMigrationHistory.cs`, `tests/Dashboard.Tests/Data/FakeRepositoryQueries.cs`
- Test: `tests/Dashboard.Tests/Configuration/DatabaseOptionsTests.cs`, `tests/Dashboard.Tests/Configuration/QueueOptionsTests.cs`, `tests/Dashboard.Tests/Queue/QueueClientsTests.cs`, `tests/Dashboard.Tests/Data/DashboardDbContextTests.cs`, `tests/Dashboard.Tests/Data/RepositoryQueriesTests.cs`, `tests/Dashboard.Tests/Data/SqlMigrationHistoryTests.cs`, `tests/Dashboard.Tests/Data/SchemaCheckTests.cs` (new); `tests/Dashboard.Tests/Components/HomeTests.cs`, `tests/Dashboard.Tests/ProgramTests.cs` (modified)

**Interfaces:**
- Consumes: `Program.RunAsync` and its order, `ExitCodes`, `LogLines`, `HomePageProbe` from Tasks 2 and 3.
- Produces:
  - `Dashboard.Configuration.DatabaseOptions`, `public sealed record : IValidatableObject`: `SectionName = "Dashboard:Database"`; `[Required(ErrorMessage = "Dashboard:Database:ConnectionString is required: set the user environment variable Dashboard__Database__ConnectionString (README: Run locally).")] string ConnectionString`; `Validate` parses with `SqlConnectionStringBuilder`, failing `Dashboard:Database:ConnectionString is not a SQL Server connection string.` on an `ArgumentException`, and `Dashboard:Database:ConnectionString must name a server (Server=) and a database (Database=).` when `DataSource` or `InitialCatalog` is empty; `public string ServerName()` and `public string DatabaseName()` return `DataSource` and `InitialCatalog`. No message ever holds the value.
  - `Dashboard.Configuration.QueueOptions`: the enqueuer's, with `Dashboard:Queue` and `Dashboard:` in every message.
  - `Dashboard.Queue.QueueClients.Create(QueueOptions options)`: the enqueuer's.
  - `Dashboard.Data.ScanRunStatus` enum: `Running`, `Completed`, `PartiallyCompleted`, `Failed`, in that order.
  - `Dashboard.Data.Repository`, `public sealed class`: `int Id`, `Guid AzureDevOpsId`, `string ProjectName`, `string Name`, `string DefaultBranch`. `Dashboard.Data.ScanRun`, `public sealed class`: `int Id`, `int RepositoryId`, `ScanRunStatus Status`, `DateTime StartedUtc`. No navigation properties: Issue 2 adds what its query needs.
  - `Dashboard.Data.DashboardDbContext`, `public sealed class : DbContext`: constructor taking `DbContextOptions<DashboardDbContext>`; `DbSet<Repository> Repositories`, `DbSet<ScanRun> ScanRuns`; `OnModelCreating` maps the tables `Repositories` and `ScanRuns`, string lengths 256 as RepoScanner's configurations, and `Status` with `HasConversion<string>()`, `HasMaxLength(20)`, `IsUnicode(false)`.
  - `Dashboard.Data.IRepositoryQueries`: `Task<int> CountAsync(CancellationToken cancellationToken)`. `RepositoryQueries`, `public sealed class`, taking `IDbContextFactory<DashboardDbContext>`: one context per call, `AsNoTracking()`.
  - `Dashboard.Data.ScanDatabaseSchema`, `public static class`: `public const string ExpectedMigration = "20260924190222_InitialCreate";`, commented with what to do when RepoScanner adds a migration.
  - `Dashboard.Data.IMigrationHistory`: `Task<string?> GetNewestMigrationAsync(CancellationToken cancellationToken)`, null when none is applied or the table is missing. `SqlMigrationHistory`, `public sealed class`, taking `IDbContextFactory<DashboardDbContext>` and `IOptions<DatabaseOptions>`: reads EF Core's `context.Database.GetAppliedMigrationsAsync(cancellationToken)`, which returns nothing when `__EFMigrationsHistory` does not exist, and returns the greatest ID by ordinal comparison; a `DbException` becomes `ScanDatabaseUnavailableException($"{ServerName()}/{DatabaseName()}: {first line of its message}", exception)`.
  - `Dashboard.Data.SchemaCheck`, `public sealed class`, taking `IMigrationHistory` and `IOptions<DatabaseOptions>`: `Task<string> CheckAsync(CancellationToken cancellationToken)` returns the migration ID when it equals `ExpectedMigration`, else throws `ScanDatabaseSchemaException` with the design's decision 12 wording: `the database is at migration {actual}; the dashboard was written for {expected}. Check src/Dashboard/Data against RepoScanner's migrations, then update ScanDatabaseSchema.ExpectedMigration`, or `no migrations are applied to {DatabaseName()}. Run RepoScanner's dotnet ef database update first`.
  - `ScanDatabaseUnavailableException(string problem, Exception innerException)` and `ScanDatabaseSchemaException(string problem)`, `public sealed class : Exception`.
  - In `RunAsync`, after `Validate()`: `string migrationId = await app.Services.GetRequiredService<SchemaCheck>().CheckAsync(shutdown);`, then `Scan database {DatabaseServer}/{DatabaseName} at migration {MigrationId}` and `Scan requests go to {QueueName}`. New catches: `ScanDatabaseUnavailableException` as `Scan database unreachable, dashboard not started: {Problem}` (1), `ScanDatabaseSchemaException` as `Scan database schema does not match, dashboard not started: {Problem}` (1). The property names avoid a bare `Server` or `Database`; the rendered line is the design's.
  - Registrations in `CreateBuilder`: `DatabaseOptions` and `QueueOptions` validated on start; `AddDbContextFactory<DashboardDbContext>((services, options) => options.UseSqlServer(...ConnectionString))`; `QueueClient` singleton from `QueueClients.Create`; `IRepositoryQueries`, `IMigrationHistory` and `SchemaCheck` singletons.
  - Test helpers: `SqliteTestDatabase`, `internal sealed class : IDisposable`, as RepoScanner's (an open in-memory connection, `EnsureCreated`, `Options`, `CreateFactory()`), and `Execute(string sql)` for raw SQL. In the same file, `TestDbContextFactory(DbContextOptions<DashboardDbContext> options) : IDbContextFactory<DashboardDbContext>`, which `CreateFactory()` returns and the unreachable test builds over its own options. `FakeMigrationHistory.Returning(string? newest)` and `FakeMigrationHistory.Throwing(Exception exception)`, static factories so a `null` is never ambiguous. `FakeRepositoryQueries(params Func<Task<int>>[] answers)`: each call takes the next answer, so one can throw and the next return. In `ProgramTests`, `private static Action<IServiceCollection> WithFakes(ProbeResult? probe, IMigrationHistory history, IRepositoryQueries queries)`, which registers the probe when given and both fakes; every `ProgramTests` run from this task on uses it.

- [ ] **Step 1: Set #96 to Doing**

- [ ] **Step 2: Add the packages**

`Microsoft.EntityFrameworkCore.SqlServer` 10.0.12, `Azure.Storage.Queues` 12.27.1 and `Azure.Identity` 1.21.0 for the app, `Microsoft.EntityFrameworkCore.Sqlite` 10.0.12 for the tests, at RepoScanner's versions, each with a comment naming its use and design decision. Then the same build and vulnerability check as Task 3 Step 2.

- [ ] **Step 3: Settings and the queue client, test first**

`QueueOptionsTests` and `QueueClientsTests` copied from the enqueuer's with `Dashboard:`. `DatabaseOptionsTests`, with `.\SQLEXPRESS` and `RepoScanner` as the good values:

- `Validate_WithAWindowsAuthenticationString_Passes`; `Validate_WhenMissing_FailsNamingTheEnvironmentVariable`; `Validate_WhenNotAConnectionString_Fails` (`not a connection string`); `Validate_WithoutAServer_Fails` and `Validate_WithoutADatabase_Fails`.
- `Validate_WhenInvalid_NeverNamesThePassword`: `Database=RepoScanner;Password=Secret-0001` fails, and no failure message contains `Secret-0001` (Review Focus 2).
- `ServerAndDatabaseName_WithAzureStyleKeywords_ReadBackExactly`: `Data Source=tcp:lumina-sql.database.windows.net,1433;Initial Catalog=RepoScanner;Authentication=Active Directory Managed Identity` passes; `ServerName()` is `tcp:lumina-sql.database.windows.net,1433` and `DatabaseName()` is `RepoScanner` (Review Focus 3).

Run them (FAIL), implement the three types and register both options groups, run them (PASS). `appsettings.json`: `Dashboard:Queue:Name` `scan-ondemand`. `appsettings.Development.json`: `Dashboard:Queue:ConnectionString` `UseDevelopmentStorage=true`. `ProgramTests.ValidArgs` gains `--Dashboard:Database:ConnectionString "Server=.\NOSUCHINSTANCE;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True"`, `--Dashboard:Queue:Name scan-test` and `--Dashboard:Queue:ConnectionString UseDevelopmentStorage=true`; the database is never contacted, because every `ProgramTests` run replaces `IMigrationHistory` and `IRepositoryQueries` with fakes.

- [ ] **Step 4: The data model and its queries, test first**

- `DashboardDbContextTests.ScanRun_ReadsBackWithItsStatusStoredAsText`: through `SqliteTestDatabase`, a repository and a `Running` scan run are saved and read back equal; `SELECT Status FROM ScanRuns` returns `Running`.
- `RepositoryQueriesTests.CountAsync_ReturnsTheNumberOfRepositories`: 0 when empty, 3 after three are added.

Run (FAIL), implement, run (PASS).

- [ ] **Step 5: The migration history and the schema check, test first**

`SqlMigrationHistoryTests`, through `SqliteTestDatabase` and a `DatabaseOptions` for `.\SQLEXPRESS` and `RepoScanner`. The history table is made by hand, as RepoScanner's migrations make it: `CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL PRIMARY KEY, "ProductVersion" TEXT NOT NULL)`.

- `GetNewestMigrationAsync_WithoutTheTable_ReturnsNull`; `GetNewestMigrationAsync_WithAnEmptyTable_ReturnsNull`.
- `GetNewestMigrationAsync_WithRowsOutOfOrder_ReturnsTheNewestById`: rows `20261001000000_AddSuppressionIndex` then `20260924190222_InitialCreate` give `20261001000000_AddSuppressionIndex` (Review Focus 4).
- `GetNewestMigrationAsync_WhenUnreachable_NamesServerAndDatabaseButNotThePassword`: a factory over SQLite with `Data Source=<a folder that does not exist>\x.db;Mode=ReadOnly`, and options `Server=.\SQLEXPRESS;Database=RepoScanner;User ID=dashboard;Password=Secret-0001`, throws `ScanDatabaseUnavailableException` whose message starts `.\SQLEXPRESS/RepoScanner: `, is one line and does not contain `Secret-0001` (Review Focus 2).

`SchemaCheckTests` with `FakeMigrationHistory.Returning` and `.Throwing`: the expected ID is returned; `20261001000000_AddSuppressionIndex` throws `ScanDatabaseSchemaException` whose message is exactly the decision 12 wording with both IDs; null throws it with `no migrations are applied to RepoScanner. Run RepoScanner's dotnet ef database update first`; a `ScanDatabaseUnavailableException` from the history goes through unchanged.

Run (FAIL), implement, register, run (PASS).

- [ ] **Step 6: Wire the check into start-up, test first**

In `ProgramTests`, every run now passes `WithFakes(...)` as `configureServices`, the Task 2 and 3 runs included, with `FakeMigrationHistory.Returning(ScanDatabaseSchema.ExpectedMigration)` and `new FakeRepositoryQueries(() => Task.FromResult(7))` unless the test says otherwise:

- `RunAsync_WhenTheSchemaDoesNotMatch_WritesOneLineAndReturnsOne`: history `20261001000000_AddSuppressionIndex`. Exit 1; one line, Fatal, starting `Scan database schema does not match, dashboard not started`, naming both IDs; no `   at `.
- `RunAsync_WhenTheDatabaseIsUnreachable_WritesOneLineAndReturnsOne`: history throwing `ScanDatabaseUnavailableException(".\NOSUCHINSTANCE/RepoScanner: A network-related error occurred", ...)`. Exit 1; one line starting `Scan database unreachable, dashboard not started`.
- `RunAsync_WithTwoSettingsMissing_WritesOneLineAndReturnsTwo`: no database connection string and no queue name. Exit 2; one line naming both.
- `RunAsync_WhenStarted_ServesTheFluentHomePage` also asserts `Scan database: 7 repositories` in the body and the lines `Scan database .\NOSUCHINSTANCE/RepoScanner at migration 20260924190222_InitialCreate` and `Scan requests go to scan-test`.

Run (FAIL), change `RunAsync` as the Interfaces block says, run (PASS).

- [ ] **Step 7: The home page, test first**

`HomeTests`, each registering a `FakeRepositoryQueries` as `IRepositoryQueries`, `Options.Create(new QueueOptions { Name = "scan-ondemand", ConnectionString = "UseDevelopmentStorage=true" })` and a `NullLogger<Home>`:

- `Render_WhileReading_ShowsTheProgressRing`: an answer that waits on a `TaskCompletionSource`; the markup contains `Reading the scan database`.
- `Render_WithSevenRepositories_ShowsTheCount`: `Scan database: 7 repositories`. `Render_WithOneRepository_SaysRepository`: `Scan database: 1 repository`.
- `Render_WithNoRepositories_SaysTheScannerAddsThem`: `Scan database: 0 repositories. The scanner adds a repository the first time it scans it`.
- `Render_WhenTheReadFails_ShowsTheErrorBar`: the answer throws; the markup contains `Can't read the scan database right now. The error is in the log` and no count.
- `Render_AfterAFailedRead_ReadsAgain`: answers throwing, then 7; two renders; the second shows `Scan database: 7 repositories` and no error bar (Review Focus 5).
- `Render_Always_NamesTheQueue`: `Scan now sends to scan-ondemand`.

Run (FAIL). Implement `Home.razor`: inject `IRepositoryQueries`, `IOptions<QueueOptions>` and `ILogger<Home>`; read in `OnInitializedAsync`; a failure is logged at Error with the exception, as `Could not read the scan database for the home page`, and shown with Fluent's `FluentMessageBar` at the error intent; the progress ring is Fluent's, labelled `Reading the scan database`. Run (PASS).

- [ ] **Step 8: Run everything**

Run: `dotnet build Dashboard.sln` then `dotnet test Dashboard.sln`
Expected: 0 warnings; every test passes; coverage at least 80%.

- [ ] **Step 9: Run it against the real database**

Ask the user to run the README's `setx` once if `[Environment]::GetEnvironmentVariable("Dashboard__Database__ConnectionString", "User")` is empty. Then, in one process with that variable read in (Global Constraints, Secrets), `dotnet run --project src/Dashboard`, and open its address in the Browser pane.
Expected: the lines `Scan database .\SQLEXPRESS/RepoScanner at migration 20260924190222_InitialCreate` and `Scan requests go to scan-ondemand`, and the home page reading `Scan database: 7 repositories` (or the current `SELECT COUNT(*) FROM Repositories`). Then the design's three manual checks under Local setup, each with its line and `$LASTEXITCODE`, saved under the workspace for the pull request.

- [ ] **Step 10: README and the design note**

README: "Run locally" (the design's Local setup), the database and queue rows of "Settings", under "Start-up checks and exit codes" the two exit 1 lines and what to do when RepoScanner adds a migration, and "Known limitations" from the design. In the design's Start-up checks, after step 3, add an italic note: *After #96, <date>: the newest migration is read with EF Core's `GetAppliedMigrationsAsync`, which returns nothing when the table does not exist, rather than the `SELECT` and SQL Server error 208 described above. The behaviour is the same, and it can be tested against SQLite.*

- [ ] **Step 11: Review, commit, Done**

After the user's review, add the files by name and commit, starting `This commit wires in the scan database and the scan-ondemand queue` and naming the dashboard's own copy of `Repositories` and `ScanRuns`, the start-up check on the newest migration with its exit 1 lines, the database and queue settings, the queue client, the home page's count, error bar and queue name, the README and the design note, ending `#96`. Set #96 to Done.
