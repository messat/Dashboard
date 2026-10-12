using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Components;
using Dashboard.Configuration;
using Dashboard.Logging;
using Microsoft.AspNetCore.Builder;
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

                    app.Logger.LogInformation("Dashboard starting in {EnvironmentName}", app.Environment.EnvironmentName);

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

            // Blazor Server: every page is interactive over the user's SignalR circuit (Issue 1 design, decision 4)
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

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
