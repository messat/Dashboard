using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Dashboard.Tests
{
    [TestFixture]
    public class ProgramTests
    {
        // Every run names its environment on the command line, so a shell's ASPNETCORE_ENVIRONMENT cannot bring in
        // appsettings.Development.json, and listens on a free port on this machine only
        private static readonly string[] ValidArgs =
        {
            "--environment", "Test",
            "--urls", "http://127.0.0.1:0"
        };

        [Test]
        public async Task RunAsync_WhenStarted_ServesTheFluentHomePage()
        {
            ProbeResult result = new ProbeResult();

            // The probe stops the app once it has the page; the timeout only stops a run that hangs
            using (CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                await Program.RunAsync(ValidArgs, services => HomePageProbe.Register(services, result), timeout.Token);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Error, Is.Null);
                Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(result.Body, Does.Contain("Code Repo Analysis"));
                Assert.That(result.Body, Does.Contain("Microsoft.FluentUI.AspNetCore.Components.bundle.scp.css"));
                Assert.That(result.Body, Does.Not.Contain("bootstrap"));
            }
        }
    }
}
