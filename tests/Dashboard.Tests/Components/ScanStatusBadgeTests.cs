using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Shared;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The scan run status badge Repositories' Last scan and Scan activity's Status share: the status named, in its own
    // class, and the ring only while the run is Running (Issue 4 design, decision 6; Issue 3 design, decision 29)
    [TestFixture]
    public class ScanStatusBadgeTests
    {
        // The class stays on the fluent-badge itself, which RepositoriesTests reads it from
        [TestCase(ScanRunStatus.Running, "status-running")]
        [TestCase(ScanRunStatus.Completed, "status-completed")]
        [TestCase(ScanRunStatus.PartiallyCompleted, "status-partially-completed")]
        [TestCase(ScanRunStatus.Failed, "status-failed")]
        public void Render_ShowsTheStatusAndItsClass(ScanRunStatus status, string badgeClass)
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<ScanStatusBadge> badge = context.Render<ScanStatusBadge>(parameters => parameters.Add(component => component.Status, status));

                IElement element = badge.Find("span.scan-status > fluent-badge");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Regex.Replace(element.TextContent, @"\s+", " ").Trim(), Is.EqualTo(status.ToString()));
                    Assert.That(element.ClassName, Is.EqualTo(badgeClass));
                }
            }
        }

        [TestCase(ScanRunStatus.Running, true)]
        [TestCase(ScanRunStatus.Completed, false)]
        [TestCase(ScanRunStatus.PartiallyCompleted, false)]
        [TestCase(ScanRunStatus.Failed, false)]
        public void Render_OnlyRunning_HasTheSpinner(ScanRunStatus status, bool hasSpinner)
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<ScanStatusBadge> badge = context.Render<ScanStatusBadge>(parameters => parameters.Add(component => component.Status, status));

                Assert.That(badge.FindAll("fluent-badge fluent-spinner"), Has.Count.EqualTo(hasSpinner ? 1 : 0));
            }
        }
    }
}
