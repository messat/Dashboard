using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Azure.Storage.Queues;
using Dashboard.Components;
using Dashboard.Components.Shared;
using Dashboard.Configuration;
using Dashboard.Data;
using Dashboard.Logging;
using Dashboard.Queue;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.FluentUI.AspNetCore.Components;
using Serilog;
using Serilog.Configuration;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Dashboard
{
    public static class Program
    {
        // Time, level, class name, message, as the scanner's and the enqueuer's
        private const string ConsoleOutputTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

        // The largest message a circuit accepts. A page view's persisted state, such as the Findings page's 50 rows, goes back
        // to the server in the message that starts the circuit, and SignalR closes a connection whose message is over its
        // limit, 32 KB by default: a page of findings is about 43 KB once protected and encoded, so with the default the
        // Findings page's circuit closed as it started and nothing on the page worked. 512 KB holds a full page of ASCII
        // findings with every column at its maximum, about 290 KB, and the app has 5 to 10 users on their own network (Issue 5
        // design, decision 30). It does not hold every page the database can give: JSON writes each character outside ASCII,
        // and each of <>&'"+, as a 6-byte \uXXXX escape, so such text at every maximum comes to about 1.5 MB, and the page
        // would then stay non-interactive (the design's Known limitations).
        internal const int MaximumCircuitMessageBytes = 512 * 1024;

        // The return value is the process exit code (see ExitCodes)
        public static async Task<int> Main(string[] args)
        {
            return await RunAsync(args, configureServices: null, CancellationToken.None);
        }

        // Separate from Main so tests can add services (such as one that requests the home page and stops the app)
        // and stop the app with a token. Internal: visible to Dashboard.Tests only (see the .csproj).
        internal static async Task<int> RunAsync(string[] args, Action<IServiceCollection>? configureServices, CancellationToken shutdown)
        {
            // Start-up logger: exists before the app is built and after it is disposed, so a failure to start is
            // always logged, as JSON or text as the host's logger will be (Issue 1 design, decision 17)
            Log.Logger = WriteToConsole(
                    new LoggerConfiguration().Enrich.WithProperty("SourceContext", typeof(Program).FullName).WriteTo,
                    ConsoleLogFormat.IsJsonBeforeTheHost(args))
                .CreateLogger();

            try
            {
                WebApplicationBuilder builder = CreateBuilder(args);
                configureServices?.Invoke(builder.Services);

                using (WebApplication app = builder.Build())
                {
                    // Every settings group is checked here, before anything is served, so a wrong setting is one line
                    // and exit 2, not a page that fails later (Issue 1 design, decision 11)
                    app.Services.GetRequiredService<IStartupValidator>().Validate();

                    // Then the scan database: reachable, and at the migration the dashboard's copy of the model was
                    // written for (Issue 1 design, decisions 10 to 12; DASH-ADR-001)
                    string migrationId = await app.Services.GetRequiredService<SchemaCheck>().CheckAsync(shutdown);

                    DatabaseOptions database = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
                    QueueOptions queue = app.Services.GetRequiredService<IOptions<QueueOptions>>().Value;
                    app.Logger.LogInformation("Dashboard starting in {EnvironmentName}", app.Environment.EnvironmentName);
                    // Named by server and database only, never the connection string, which may hold a password
                    app.Logger.LogInformation("Scan database {DatabaseServer}/{DatabaseName} at migration {MigrationId}", database.ServerName(), database.DatabaseName(), migrationId);
                    app.Logger.LogInformation("Scan requests go to {QueueName}", queue.Name);

                    MapPipeline(app);

                    // Serves until Ctrl+C, the host stopping the app, or the token: IHost's RunAsync, not WebApplication's
                    await app.RunAsync(shutdown);
                }

                return ExitCodes.Success;
            }
            catch (OptionsValidationException exception)
            {
                // A settings problem is fixed by changing settings, not code: list what is wrong, no stack trace
                Log.Fatal("Invalid configuration, dashboard not started: {ValidationFailures}", exception.Failures);
                return ExitCodes.InvalidConfiguration;
            }
            catch (AggregateException exception) when (exception.InnerExceptions.All(inner => inner is OptionsValidationException))
            {
                // Each settings group is checked on its own, so with more than one wrong the validator reports them
                // together: still one line, exit 2
                IEnumerable<string> failures = exception.InnerExceptions.Cast<OptionsValidationException>().SelectMany(inner => inner.Failures);
                Log.Fatal("Invalid configuration, dashboard not started: {ValidationFailures}", failures);
                return ExitCodes.InvalidConfiguration;
            }
            catch (ScanDatabaseUnavailableException exception)
            {
                // The server, the database and the first line of the error: one line, no stack trace (decision 12)
                Log.Fatal("Scan database unreachable, dashboard not started: {Problem}", exception.Message);
                return ExitCodes.Failure;
            }
            catch (ScanDatabaseSchemaException exception)
            {
                // What the database is at and what to do about it: one line, no stack trace (decision 12)
                Log.Fatal("Scan database schema does not match, dashboard not started: {Problem}", exception.Message);
                return ExitCodes.Failure;
            }
            catch (Exception exception)
            {
                // Anything else is unexpected: log it with the full exception so it can be diagnosed
                Log.Fatal(exception, "Dashboard failed");
                return ExitCodes.Failure;
            }
            finally
            {
                // Write out anything still buffered before the process exits
                await Log.CloseAndFlushAsync();
            }
        }

        // Configures the app's settings and services without building it, so tests can inspect them
        public static WebApplicationBuilder CreateBuilder(string[] args)
        {
            WebApplicationOptions options = new WebApplicationOptions
            {
                Args = args,
                // The app's own name, not the test runner's, so its static assets manifest is found under a test too
                ApplicationName = typeof(Program).Assembly.GetName().Name,
                // The app's own folder, so appsettings files are found wherever the app is started from, as the
                // enqueuer's are
                ContentRootPath = AppContext.BaseDirectory
            };

            WebApplicationBuilder builder = WebApplication.CreateBuilder(options);

            // Remove the default logging providers (Console, Debug, EventSource, EventLog): Serilog is the only place
            // logs go
            builder.Logging.ClearProviders();

            // Text in Development, JSON elsewhere, unless Dashboard:Logging:Format says (Issue 1 design, decision 17)
            bool json = ConsoleLogFormat.IsJson(builder.Configuration[ConsoleLogFormat.SettingName], builder.Environment.EnvironmentName);
            builder.Services.AddSerilog(logger => WriteToConsole(logger
                // Our own code logs from Information upwards
                .MinimumLevel.Information()
                // Framework messages only when they matter
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                // Except the address the app listens on, which a person running it locally needs to open
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                // The host's own "Hosting failed to start" error is not needed: RunAsync logs every start-up failure
                // once, with the matching exit code
                .MinimumLevel.Override("Microsoft.Extensions.Hosting", LogEventLevel.Fatal)
                // Adds the properties pushed to Serilog's LogContext to every line written while they are pushed
                .Enrich.FromLogContext()
                .WriteTo, json),
                // Keep the start-up logger in Log.Logger: the host's logger is disposed with the app, before RunAsync's
                // catch blocks run
                preserveStaticLogger: true);

            // How the console writes log lines: checked at start-up, so a wrong Dashboard:Logging:Format is one line and
            // exit 2 like any setting
            builder.Services.AddOptions<LoggingOptions>()
                .Bind(builder.Configuration.GetSection(LoggingOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            // The scan database: Dashboard:Database, checked at start-up like every group (RepoScanner ADR-022)
            builder.Services.AddOptions<DatabaseOptions>()
                .Bind(builder.Configuration.GetSection(DatabaseOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            // The scan-ondemand queue: Dashboard:Queue, checked the same way
            builder.Services.AddOptions<QueueOptions>()
                .Bind(builder.Configuration.GetSection(QueueOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            // The dashboard's own copy of the scan database's model (DASH-ADR-001). A factory, so each query makes a
            // short-lived context rather than one living as long as a user's circuit (Issue 1 design, decision 9).
            builder.Services.AddDbContextFactory<DashboardDbContext>((services, database) =>
                database.UseSqlServer(services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString));
            builder.Services.AddSingleton<IRepositoryQueries, RepositoryQueries>();
            // The Repositories page's read, a short-lived context per call like the one above (Issue 3 design, decision 23)
            builder.Services.AddSingleton<IRepositoryListQueries, RepositoryListQueries>();
            // The Home page's one read, an object for every circuit as the other pages' reads are (Issue 6 design, decision 3)
            builder.Services.AddSingleton<IHomeQueries, HomeQueries>();
            // The Scan activity page's read, the same way: a singleton, a short-lived context per call (Issue 4 design, decision 9)
            builder.Services.AddSingleton<IScanRunQueries, ScanRunQueries>();
            // The Findings page's read, the same way, and it reads the clock registered below (Issue 5 design, decision 11)
            builder.Services.AddSingleton<IFindingQueries, FindingQueries>();
            // The name a triage change is saved under: the Windows account the dashboard runs under, while there is no sign-in
            // (Issue 5 design, decision 2; DASH-ADR-004)
            builder.Services.AddSingleton<ITriageActor, LocalTriageActor>();
            // The triage writes, the same way as the reads: a singleton, a short-lived context per call, with the clock
            // registered below (Issue 5 design, decisions 40 and 46)
            builder.Services.AddSingleton<IFindingTriage, FindingTriage>();
            // The address a finding's page goes back to, kept for each circuit: a circuit is a browser tab, and each tab has
            // its own list as the person last left it (Issue 5 design, decision 35)
            builder.Services.AddScoped<FindingsListAddress>();

            // The clock behind the page's 10-second re-read, so tests move it by hand rather than wait (decision 32). Also the
            // clock a false positive's state is judged against (Issue 5 design, decision 9).
            builder.Services.AddSingleton(TimeProvider.System);

            // The start-up check that the database is at the migration the model was written for (decision 10)
            builder.Services.AddSingleton<IMigrationHistory, SqlMigrationHistory>();
            builder.Services.AddSingleton<SchemaCheck>();

            // The queue Scan now sends to: Azurite's connection string locally, the app's managed identity in Azure
            // (Issue 1 design, decision 14). Building the client makes no network call; nothing contacts the queue
            // until Scan now sends (decision 13).
            builder.Services.AddSingleton<QueueClient>(services => QueueClients.Create(services.GetRequiredService<IOptions<QueueOptions>>().Value));

            // Scan now: the enqueuer's sender on that client, and the click's read, send and log. One of each, shared by
            // every circuit, since neither holds anything per click (Issue 3 design, decisions 18 to 22).
            builder.Services.AddSingleton<ScanRequestSender>();
            builder.Services.AddSingleton<IScanNow, ScanNow>();

            // Blazor Server: every page is interactive over the user's SignalR circuit (Issue 1 design, decision 4)
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents()
                .AddHubOptions(options => options.MaximumReceiveMessageSize = MaximumCircuitMessageBytes);

            // Fluent UI Blazor's services, such as dialogs and message bars (Issue 1 design, decision 5; DASH-ADR-002)
            builder.Services.AddFluentUIComponents();

            return builder;
        }

        // The template's middleware and endpoints, unchanged
        public static void MapPipeline(WebApplication app)
        {
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error", createScopeForErrors: true);
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            app.UseHttpsRedirection();

            app.UseAntiforgery();

            app.MapStaticAssets();
            app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode();
        }

        // One CLEF JSON object per line for Log Analytics, with the finished message and every property, or the
        // readable text line (RepoScanner ADR-028)
        private static LoggerConfiguration WriteToConsole(LoggerSinkConfiguration writeTo, bool json)
        {
            return json
                ? writeTo.Console(new RenderedCompactJsonFormatter())
                : writeTo.Console(outputTemplate: ConsoleOutputTemplate);
        }
    }
}
