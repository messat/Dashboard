using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dashboard.Tests
{
    // What HomePageProbe saw when it asked the running app for its home page
    internal sealed class ProbeResult
    {
        public HttpStatusCode? StatusCode { get; set; }

        public string Body { get; set; } = string.Empty;

        // The request's own failure, if it had one, so a test can say why there is no status code
        public string? Error { get; set; }
    }

    // Started with the app by Program.RunAsync's configureServices: once the server is listening, it GETs "/" as a
    // browser would, keeps the answer, then stops the app, so RunAsync returns and the test can assert on what was
    // served (Issue 1 plan, Task 2)
    internal sealed class HomePageProbe : IHostedService
    {
        private readonly IHostApplicationLifetime _lifetime;
        private readonly IServer _server;
        private readonly ProbeResult _result;

        public HomePageProbe(IHostApplicationLifetime lifetime, IServer server, ProbeResult result)
        {
            _lifetime = lifetime;
            _server = server;
            _result = result;
        }

        public static void Register(IServiceCollection services, ProbeResult result)
        {
            services.AddSingleton(result);
            services.AddHostedService<HomePageProbe>();
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            // ApplicationStarted fires after the server is listening; hosted services start before it is
            _lifetime.ApplicationStarted.Register(() => _ = FetchThenStopAsync());
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        private async Task FetchThenStopAsync()
        {
            try
            {
                // --urls http://127.0.0.1:0 asks for any free port; the feature holds the one the server took
                string address = _server.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
                using (HttpClient client = new HttpClient { BaseAddress = new Uri(address) })
                {
                    using (HttpResponseMessage response = await client.GetAsync(new Uri("/", UriKind.Relative)))
                    {
                        _result.StatusCode = response.StatusCode;
                        _result.Body = await response.Content.ReadAsStringAsync();
                    }
                }
            }
            catch (Exception exception)
            {
                _result.Error = exception.ToString();
            }
            finally
            {
                _lifetime.StopApplication();
            }
        }
    }
}
