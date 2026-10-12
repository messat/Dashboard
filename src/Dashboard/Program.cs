using System;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Dashboard
{
    public static class Program
    {
        public static async Task Main(string[] args)
        {
            await RunAsync(args, configureServices: null, CancellationToken.None);
        }

        // Separate from Main so tests can add services (such as one that requests the home page and stops the app)
        // and stop the app with a token. Internal: visible to Dashboard.Tests only (see the .csproj).
        internal static async Task RunAsync(string[] args, Action<IServiceCollection>? configureServices, CancellationToken shutdown)
        {
            WebApplicationBuilder builder = CreateBuilder(args);
            configureServices?.Invoke(builder.Services);

            using (WebApplication app = builder.Build())
            {
                MapPipeline(app);

                // Serves until Ctrl+C, the host stopping the app, or the token: IHost's RunAsync, not WebApplication's
                await app.RunAsync(shutdown);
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
    }
}
