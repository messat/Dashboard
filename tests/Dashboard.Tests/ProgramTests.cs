using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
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
            int exitCode = 0;

            await CaptureConsoleAsync(async () => exitCode = await RunAsync(ValidArgs, services => HomePageProbe.Register(services, result)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.Zero);
                Assert.That(result.Error, Is.Null);
                Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(result.Body, Does.Contain("Code Repo Analysis"));
                Assert.That(result.Body, Does.Contain("Microsoft.FluentUI.AspNetCore.Components.bundle.scp.css"));
                Assert.That(result.Body, Does.Not.Contain("bootstrap"));
            }
        }

        // A settings problem is fixed by changing settings, not code: one line, no stack trace, exit 2 (RepoScanner ADR-022)
        [Test]
        public async Task RunAsync_WithAWrongLogFormat_WritesOneLineAndReturnsTwo()
        {
            int exitCode = 0;

            string output = await CaptureConsoleAsync(async () => exitCode = await RunAsync(With("--Dashboard:Logging:Format", "Xml"), configureServices: null));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.InvalidConfiguration));
                Assert.That(lines, Has.Count.EqualTo(1));
                Assert.That(LogLines.Level(lines[0]), Is.EqualTo("Fatal"));
                Assert.That(LogLines.Message(lines[0]), Does.StartWith("Invalid configuration, dashboard not started"));
                Assert.That(LogLines.Message(lines[0]), Does.Contain("Dashboard:Logging:Format must be Text or Json"));
                Assert.That(output, Does.Not.Contain("   at "));
            }
        }

        // RepoScanner ADR-028: one JSON object per line outside Development, every property at the top level
        [Test]
        public async Task RunAsync_OutsideDevelopment_WritesEveryLineAsJson()
        {
            string output = await CaptureConsoleAsync(() => RunAsync(ValidArgs, services => HomePageProbe.Register(services, new ProbeResult())));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            Assert.That(lines.Any(line => LogLines.Message(line).StartsWith("Dashboard starting in", StringComparison.Ordinal)
                && LogLines.Value(line, "EnvironmentName") == "Test"), Is.True, output);
        }

        [Test]
        public async Task RunAsync_InDevelopment_WritesText()
        {
            string[] args = { "--environment", "Development", "--urls", "http://127.0.0.1:0" };

            string output = await CaptureConsoleAsync(() => RunAsync(args, services => HomePageProbe.Register(services, new ProbeResult())));

            string[] lines = NonEmptyLines(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(lines, Has.None.StartsWith("{"));
                Assert.That(lines, Has.Some.Contains("Dashboard starting in Development"));
            }
        }

        // The address to open, which a person running the app locally needs: Microsoft.Hosting.Lifetime stays at
        // Information while the rest of Microsoft's logging is at Warning
        [Test]
        public async Task RunAsync_WhenStarted_LogsTheAddressItListensOn()
        {
            string output = await CaptureConsoleAsync(() => RunAsync(ValidArgs, services => HomePageProbe.Register(services, new ProbeResult())));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            Assert.That(lines.Any(line => LogLines.Message(line).StartsWith("Now listening on", StringComparison.Ordinal)
                && (LogLines.Value(line, "address") ?? string.Empty).StartsWith("http://127.0.0.1:", StringComparison.Ordinal)), Is.True, output);
        }

        // ValidArgs followed by extra settings: a repeated key's last value wins, for the host and the start-up logger
        private static string[] With(params string[] extra)
        {
            return ValidArgs.Concat(extra).ToArray();
        }

        // Program.RunAsync with a timeout that only stops a run that hangs: a probe stops a run that serves
        private static async Task<int> RunAsync(string[] args, Action<IServiceCollection>? configureServices)
        {
            using (CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                return await Program.RunAsync(args, configureServices, timeout.Token);
            }
        }

        // The lines of text output, without the blank ones
        private static string[] NonEmptyLines(string output)
        {
            return output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }

        // Runs the given code with the console redirected, and returns everything it wrote
        private static async Task<string> CaptureConsoleAsync(Func<Task> action)
        {
            TextWriter originalOut = Console.Out;

            using (StringWriter output = new StringWriter())
            {
                Console.SetOut(output);
                try
                {
                    await action();
                }
                finally
                {
                    Console.SetOut(originalOut);
                }

                return output.ToString();
            }
        }
    }
}
