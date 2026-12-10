using System;
using Dashboard.Logging;
using NUnit.Framework;

namespace Dashboard.Tests.Logging
{
    // Text for a person at a terminal, JSON for Log Analytics, decided the same way for the start-up logger and the
    // host's (Issue 1 design, decision 17). As the enqueuer's ConsoleLogFormatTests, with Dashboard: for Enqueuer:, and
    // ASPNETCORE_ENVIRONMENT, which a web app reads before DOTNET_ENVIRONMENT.
    [TestFixture]
    public class ConsoleLogFormatTests
    {
        [TestCase(null, "Development", false)]
        [TestCase(null, "Production", true)]
        [TestCase(null, "Staging", true)]
        // The environment every ProgramTests run uses
        [TestCase(null, "Test", true)]
        [TestCase("Text", "Production", false)]
        [TestCase("Json", "Development", true)]
        // .NET settings usually ignore case, so json and TEXT are taken as Json and Text
        [TestCase("json", "Development", true)]
        [TestCase("TEXT", "Production", false)]
        // Empty counts as not set (LoggingOptions accepts it), so the environment's default
        [TestCase("", "Production", true)]
        [TestCase("", "Development", false)]
        // LoggingOptions rejects any other value (exit 2); until then, the environment's default
        [TestCase("Xml", "Production", true)]
        [TestCase("Xml", "Development", false)]
        public void IsJson_ChoosesBySettingThenEnvironment(string? setting, string environment, bool expected)
        {
            Assert.That(ConsoleLogFormat.IsJson(setting, environment), Is.EqualTo(expected));
        }

        // The start-up logger exists before configuration is read, so it reads the command line itself
        [TestCase(new[] { "--environment", "Development" }, false)]
        [TestCase(new[] { "--environment", "Production" }, true)]
        [TestCase(new[] { "--environment", "Development", "--Dashboard:Logging:Format", "Json" }, true)]
        [TestCase(new[] { "--environment", "Production", "--Dashboard:Logging:Format", "text" }, false)]
        public void IsJsonBeforeTheHost_ReadsTheCommandLine(string[] args, bool expected)
        {
            bool isJson = WithEnvironment(aspNetCore: null, dotnet: null, () => ConsoleLogFormat.IsJsonBeforeTheHost(args));

            Assert.That(isJson, Is.EqualTo(expected));
        }

        [Test]
        public void IsJsonBeforeTheHost_WithoutAnEnvironmentArgument_UsesDotnetEnvironment()
        {
            bool isJson = WithEnvironment(aspNetCore: null, dotnet: "Development", () => ConsoleLogFormat.IsJsonBeforeTheHost(new string[0]));

            Assert.That(isJson, Is.False);
        }

        // dotnet run sets ASPNETCORE_ENVIRONMENT from launchSettings.json, not DOTNET_ENVIRONMENT, so a local run's
        // start-up lines must come out as text, as the host's do (Issue 1 plan, Review Focus 1)
        [Test]
        public void IsJsonBeforeTheHost_WithAspNetCoreEnvironmentDevelopment_IsText()
        {
            bool isJson = WithEnvironment(aspNetCore: "Development", dotnet: null, () => ConsoleLogFormat.IsJsonBeforeTheHost(new string[0]));

            Assert.That(isJson, Is.False);
        }

        // A WebApplicationBuilder reads ASPNETCORE_ENVIRONMENT after DOTNET_ENVIRONMENT, so it wins
        [Test]
        public void IsJsonBeforeTheHost_WithBothEnvironmentVariables_AspNetCoreWins()
        {
            bool isJson = WithEnvironment(aspNetCore: "Development", dotnet: "Production", () => ConsoleLogFormat.IsJsonBeforeTheHost(new string[0]));

            Assert.That(isJson, Is.False);
        }

        [Test]
        public void IsJsonBeforeTheHost_WithAnEnvironmentArgument_PrefersItToBothVariables()
        {
            bool isJson = WithEnvironment(aspNetCore: "Development", dotnet: "Development", () => ConsoleLogFormat.IsJsonBeforeTheHost(new[] { "--environment", "Test" }));

            Assert.That(isJson, Is.True);
        }

        // Sets both environment variables for one call and puts back what was there, so a developer's shell cannot
        // change a result and no test leaks its values into another
        private static bool WithEnvironment(string? aspNetCore, string? dotnet, Func<bool> call)
        {
            string? aspNetCoreBefore = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
            string? dotnetBefore = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", aspNetCore);
            Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", dotnet);
            try
            {
                return call();
            }
            finally
            {
                Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", aspNetCoreBefore);
                Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", dotnetBefore);
            }
        }
    }
}
