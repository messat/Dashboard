using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Overview;
using Dashboard.Tests.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // Open findings per repository, drawn in HTML with no chart library (DASH-ADR-003): a row per repository, each segment a
    // link to its repository's findings of its severity, with one tooltip, the legend's totals, and the spinner while the
    // first read runs (Issue 6 design, decisions 11 to 16 and 30)
    [TestFixture]
    public class RepositoryBarsTests
    {
        [Test]
        public void Render_DrawsARowPerRepository()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<RepositoryBars> bars = Rendered(context);

                IReadOnlyList<IElement> rows = bars.FindAll(".bar-row");
                IElement first = rows[0];
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(bars.Find("section").GetAttribute("aria-label"), Is.EqualTo("Open findings per repository"));
                    Assert.That(TextOf(bars.Find("h2")), Is.EqualTo("Open findings per repository"));
                    Assert.That(TextOf(bars.Find(".caption")), Is.EqualTo("Sorted by Critical. Click a segment to open it in Findings."));
                    Assert.That(rows, Has.Count.EqualTo(6));
                    Assert.That(TextOf(first.QuerySelector("a.name")!), Is.EqualTo("victim-repo"));
                    Assert.That(first.QuerySelector("a.name")?.GetAttribute("href"), Is.EqualTo("/findings?repo=6"));
                    Assert.That(TextOf(first.QuerySelector(".project")!), Is.EqualTo("Kudos Wall · 36c582af"));
                    Assert.That(TextOf(first.QuerySelector(".total")!), Is.EqualTo("14"));
                    Assert.That(TextOf(first.QuerySelector(".label fluent-tooltip")!), Does.StartWith("Azure DevOps ID 36c582af"));
                }
            }
        }

        [Test]
        public void Render_ARowWithNothingOpen_SaysSo()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<RepositoryBars> bars = Rendered(context);

                IElement powerPlatform = bars.FindAll(".bar-row").Last();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(powerPlatform.QuerySelector("a.name")!), Is.EqualTo("Power Platform ALM"));
                    Assert.That(TextOf(powerPlatform.QuerySelector(".empty")!), Is.EqualTo("No open findings"));
                    Assert.That(powerPlatform.QuerySelectorAll("a.segment"), Is.Empty);
                    Assert.That(TextOf(powerPlatform.QuerySelector(".total.muted")!), Is.EqualTo("0"));
                }
            }
        }

        // Every segment a real link, named for screen readers, and as wide as its share of the largest total (decisions 14
        // and 15)
        [Test]
        public void Render_EachSegmentLinksToItsRepositoryAndSeverity()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<RepositoryBars> bars = Rendered(context);

                IReadOnlyList<IElement> segments = RowOf(bars, 4).QuerySelectorAll("a.segment").ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(segments.Select(segment => segment.GetAttribute("href")), Is.EqualTo(new[]
                    {
                        "/findings?repo=4&severity=Critical", "/findings?repo=4&severity=High", "/findings?repo=4&severity=Medium", "/findings?repo=4&severity=Low"
                    }));
                    Assert.That(segments.Select(segment => segment.ClassList.Contains("severity-critical") || segment.ClassList.Contains("severity-high") || segment.ClassList.Contains("severity-medium") || segment.ClassList.Contains("severity-low")), Has.All.True);
                    Assert.That(segments[0].GetAttribute("aria-label"), Is.EqualTo("ProblemApp, Kudos Wall, Critical: 1 open finding"));
                    Assert.That(segments[1].GetAttribute("aria-label"), Is.EqualTo("ProblemApp, Kudos Wall, High: 3 open findings"));
                    // 1 of the largest total, 14, in the invariant culture
                    Assert.That(segments[0].GetAttribute("style"), Is.EqualTo("flex: 0 1 7.1429%"));
                    Assert.That(segments[0].Id, Is.EqualTo("bar-4-critical"));
                }
            }
        }

        [Test]
        public void Render_SegmentTooltip_HasThreeLines()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<RepositoryBars> bars = Rendered(context);

                IElement tooltip = bars.Find("fluent-tooltip[anchor='bar-1-high']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(tooltip.QuerySelector(".tooltip-body > .tooltip-title")!), Is.EqualTo("victim-repo · Kudos Wall · a94e21f6"));
                    Assert.That(TextOf(tooltip.QuerySelector(".tooltip-body > .tooltip-count")!), Is.EqualTo("High · 8 open findings"));
                    Assert.That(tooltip.QuerySelector(".tooltip-count .swatch.severity-high"), Is.Not.Null);
                    Assert.That(TextOf(tooltip.QuerySelector(".tooltip-body > .tooltip-hint")!), Is.EqualTo("Click to open in Findings"));
                }
            }
        }

        [Test]
        public void Render_Legend_InOrder()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<RepositoryBars> bars = Rendered(context);

                Assert.That(bars.FindAll(".legend fluent-badge").Select(TextOf), Is.EqualTo(new[] { "Critical 5", "High 21", "Medium 24", "Low 7" }));
            }
        }

        // HomeLoading.dc.html: the heading stays, with the spinner and its words, and no rows (decision 30)
        [Test]
        public void Render_Null_DrawsTheSpinner()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<RepositoryBars> bars = context.Render<RepositoryBars>(parameters => parameters.Add(component => component.Chart, null));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(bars.Find("h2")), Is.EqualTo("Open findings per repository"));
                    Assert.That(bars.FindAll("fluent-spinner"), Has.Count.EqualTo(1));
                    Assert.That(TextOf(bars.Find(".loading")), Is.EqualTo("Reading the scan database"));
                    Assert.That(bars.FindAll(".bar-row, .legend"), Is.Empty);
                }
            }
        }

        [Test]
        public void Render_LinksHaveNoClickHandlers()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<RepositoryBars> bars = Rendered(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(bars.FindAll("a"), Has.Count.EqualTo(6 + 17));
                    Assert.That(LinkHandlers.In(bars), Is.Empty);
                }
            }
        }

        private static IRenderedComponent<RepositoryBars> Rendered(BunitContext context)
        {
            return context.Render<RepositoryBars>(parameters => parameters.Add(component => component.Chart, HomeFigures.Bars(SampleHome.Local())));
        }

        private static IElement RowOf(IRenderedComponent<RepositoryBars> bars, int repositoryId)
        {
            return bars.Find($"#bar-{repositoryId}-name").Closest(".bar-row")!;
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
