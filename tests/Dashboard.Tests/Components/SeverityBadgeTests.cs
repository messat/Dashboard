using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Shared;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The severity badge the Findings page draws, and the finding's own page will: the name always shown, in its own class,
    // so colour never carries the meaning alone (Issue 5 design, decision 16)
    [TestFixture]
    public class SeverityBadgeTests
    {
        // The class stays on the fluent-badge itself, as ScanStatusBadge's does
        [TestCase(Severity.Critical, "severity-critical")]
        [TestCase(Severity.High, "severity-high")]
        [TestCase(Severity.Medium, "severity-medium")]
        [TestCase(Severity.Low, "severity-low")]
        public void Render_ShowsTheNameAndClass(Severity severity, string badgeClass)
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<SeverityBadge> badge = context.Render<SeverityBadge>(parameters => parameters.Add(component => component.Severity, severity));

                IElement element = badge.Find("span.severity-badge > fluent-badge");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Regex.Replace(element.TextContent, @"\s+", " ").Trim(), Is.EqualTo(severity.ToString()));
                    Assert.That(element.ClassName, Is.EqualTo(badgeClass));
                }
            }
        }

        // Home's legend: the name, then the total, "Critical 5", still with its class (Issue 6 design, decision 11)
        [Test]
        public void Render_WithACount_WritesNameThenCount()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<SeverityBadge> badge = context.Render<SeverityBadge>(parameters => parameters
                    .Add(component => component.Severity, Severity.Critical)
                    .Add(component => component.Count, 5));

                IElement element = badge.Find("span.severity-badge > fluent-badge");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Regex.Replace(element.TextContent, @"\s+", " ").Trim(), Is.EqualTo("Critical 5"));
                    Assert.That(element.ClassName, Is.EqualTo("severity-critical"));
                }
            }
        }
    }
}
