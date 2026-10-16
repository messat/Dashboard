using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Overview;
using Dashboard.Data;
using Dashboard.Tests.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // Needs attention: one line per repository per reason, each one plain link with its badge, its repository, its words
    // and a chevron, the UTC time in a tooltip on Failed and Stale, a line of its own when nothing needs attention, and three
    // shimmering lines while the first read runs (Issue 6 design, decisions 24 to 26 and 30)
    [TestFixture]
    public class NeedsAttentionTests
    {
        private static readonly DateTime Old = new DateTime(2026, 10, 1, 2, 0, 0);

        [Test]
        public void Render_DrawsEachLineAsOneLinkWithItsBadge()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<NeedsAttention> list = Rendered(context, OneOfEach());

                IReadOnlyList<IElement> lines = list.FindAll("a.line");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(list.Find("section").GetAttribute("aria-label"), Is.EqualTo("Needs attention"));
                    Assert.That(TextOf(list.Find("h2")), Is.EqualTo("Needs attention"));
                    Assert.That(TextOf(list.Find(".caption")), Is.EqualTo("Failed scans, repositories not scanned for 7 days or more, and anything Critical. Each line opens the scans or findings behind it."));
                    Assert.That(lines.Select(line => line.GetAttribute("href")), Is.EqualTo(new[] { "/scans?repo=4", "/findings?repo=5", "/findings?repo=3&severity=Critical" }));
                    Assert.That(lines[0].QuerySelector(".badge fluent-badge.status-failed")?.TextContent.Trim(), Is.EqualTo("Failed"));
                    Assert.That(lines[1].QuerySelector(".badge fluent-badge.stale")?.TextContent.Trim(), Is.EqualTo("Stale"));
                    Assert.That(lines[2].QuerySelector(".badge fluent-badge.severity-critical")?.TextContent.Trim(), Is.EqualTo("Critical"));
                    Assert.That(lines.Select(line => TextOf(line.QuerySelector(".text")!)), Is.EqualTo(new[]
                    {
                        "Last scan failed 10 h ago. The error is in the scanner's log.", "Not scanned for 15 days", "2 Critical findings open"
                    }));
                    Assert.That(TextOf(lines[0].QuerySelector(".repository")!), Is.EqualTo("ProblemApp · Kudos Wall"));
                    Assert.That(lines.Select(line => line.QuerySelector("svg.plain-icon") is not null), Has.All.True);
                }
            }
        }

        [Test]
        public void Render_ShowsTheTwinsProjectLine()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<NeedsAttention> list = Rendered(context, SampleHome.Local());

                Assert.That(list.FindAll("a.line .repository").Select(TextOf), Is.EqualTo(new[]
                {
                    "victim-repo · Kudos Wall · 36c582af", "victim-repo · Kudos Wall · a94e21f6", "ProblemApp · Kudos Wall"
                }));
            }
        }

        // The UTC time on the words that give a time, as every time in the dashboard has (the brief)
        [Test]
        public void Render_FailedAndStaleTimes_HaveTooltips()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<NeedsAttention> list = Rendered(context, OneOfEach());

                IReadOnlyList<IElement> lines = list.FindAll("a.line");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(lines[0].QuerySelector("fluent-tooltip")!), Is.EqualTo("2026-10-16 02:00 UTC"));
                    Assert.That(lines[0].QuerySelector("fluent-tooltip")?.GetAttribute("anchor"), Is.EqualTo(lines[0].QuerySelector(".text")?.Id));
                    Assert.That(TextOf(lines[1].QuerySelector("fluent-tooltip")!), Is.EqualTo("2026-10-01 02:00 UTC"));
                    Assert.That(lines[2].QuerySelector("fluent-tooltip"), Is.Null);
                }
            }
        }

        [Test]
        public void Render_WithNoLines_SaysNothingNeedsAttention()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<NeedsAttention> list = context.Render<NeedsAttention>(parameters => parameters.Add(component => component.Lines, Array.Empty<AttentionLine>()));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(list.Find(".nothing")), Is.EqualTo("Nothing needs attention: no failed scans, every repository scanned in the last 7 days, and nothing Critical open."));
                    Assert.That(list.FindAll("a"), Is.Empty);
                }
            }
        }

        // HomeLoading.dc.html: the heading and caption stay, with three shimmering lines (decision 30)
        [Test]
        public void Render_Null_DrawsThreeSkeletonLines()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<NeedsAttention> list = context.Render<NeedsAttention>(parameters => parameters.Add(component => component.Lines, null));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(list.Find("h2")), Is.EqualTo("Needs attention"));
                    Assert.That(list.FindAll(".line"), Has.Count.EqualTo(3));
                    Assert.That(list.FindAll(".line"), Has.All.Matches<IElement>(line => line.QuerySelectorAll(".fluent-skeleton").Length == 3));
                    Assert.That(list.FindAll("a"), Is.Empty);
                }
            }
        }

        [Test]
        public void Render_LinksHaveNoClickHandlers()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<NeedsAttention> list = Rendered(context, OneOfEach());

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(list.FindAll("a"), Has.Count.EqualTo(3));
                    Assert.That(LinkHandlers.In(list), Is.Empty);
                }
            }
        }

        // ProblemApp's newest run failed this morning, DynamicsWorkbench was last scanned on 1 Oct, and Kudos-Wall has 2 Critical
        private static HomeOverview OneOfEach()
        {
            DateTime fresh = new DateTime(2026, 10, 16, 2, 0, 0);
            return SampleHome.Of(0, 0, 2,
                SampleHome.Repository(4, new LatestScan(1, ScanRunStatus.Failed, fresh)),
                SampleHome.Repository(5, new LatestScan(2, ScanRunStatus.Completed, Old)),
                SampleHome.Repository(3, new LatestScan(3, ScanRunStatus.Completed, fresh), critical: 2));
        }

        private static IRenderedComponent<NeedsAttention> Rendered(BunitContext context, HomeOverview overview)
        {
            return context.Render<NeedsAttention>(parameters => parameters.Add(component => component.Lines, HomeFigures.NeedsAttention(overview, SampleHome.Now)));
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
