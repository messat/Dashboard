using System.IO;
using NUnit.Framework;

namespace Dashboard.Tests.Branding
{
    // The app's own colours, each pinned to the token sheet (docs/design/mockups/Tokens.dc.html), so a typo cannot slip
    // into a severity or status colour (Issue 2 design, decision 7 and The theme)
    [TestFixture]
    public class TokensTests
    {
        private static readonly string TokensCss = File.ReadAllText(Path.Combine(RepositoryRoot.FullPath, "src", "Dashboard", "wwwroot", "css", "tokens.css"));

        [TestCase("--dash-severity-critical", "#962040")]
        [TestCase("--dash-severity-critical-text", "#FFFFFF")]
        [TestCase("--dash-severity-high", "#C74E0A")]
        [TestCase("--dash-severity-high-text", "#FFFFFF")]
        [TestCase("--dash-severity-medium", "#EAA300")]
        [TestCase("--dash-severity-medium-text", "#242424")]
        [TestCase("--dash-severity-low", "#4A6B80")]
        [TestCase("--dash-severity-low-text", "#FFFFFF")]
        [TestCase("--dash-status-resolved", "#107C10")]
        [TestCase("--dash-status-resolved-text", "#FFFFFF")]
        [TestCase("--dash-status-completed", "var(--dash-status-resolved)")]
        [TestCase("--dash-status-completed-text", "var(--dash-status-resolved-text)")]
        [TestCase("--dash-status-partially-completed", "var(--dash-severity-medium)")]
        [TestCase("--dash-status-partially-completed-text", "var(--dash-severity-medium-text)")]
        [TestCase("--dash-status-failed", "var(--dash-severity-critical)")]
        [TestCase("--dash-status-failed-text", "var(--dash-severity-critical-text)")]
        [TestCase("--dash-type-secret", "#A86B00")]
        [TestCase("--dash-type-package", "#3B5BDB")]
        [TestCase("--dash-type-code-pattern", "#0E8A6C")]
        public void TokensCss_DefinesEachVariableWithTheTokenSheetsValue(string variable, string value)
        {
            Assert.That(TokensCss, Does.Contain($"{variable}: {value};"));
        }
    }
}
