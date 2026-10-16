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
    // Home's five stat cards: each card one link, its label, value and line, the severity badge on Critical and High and the
    // run's status badge on Last scan, and five shimmering cards while the first read runs (Issue 6 design, decisions 7, 8
    // and 30)
    [TestFixture]
    public class StatCardsTests
    {
        [Test]
        public void Render_DrawsEachCardAsOneLink()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<StatCards> cards = context.Render<StatCards>(parameters => parameters
                    .Add(component => component.Cards, HomeFigures.Cards(SampleHome.Local(), SampleHome.Now)));

                IReadOnlyList<IElement> links = cards.FindAll("a.stat-card");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(links.Select(link => link.GetAttribute("href")), Is.EqualTo(new[] { "/findings", "/findings?severity=Critical", "/findings?severity=High", "/repositories", "/scans" }));
                    Assert.That(links.Select(link => TextOf(link.QuerySelector(".label")!)), Is.EqualTo(new[] { "Open findings", "Critical", "High", "Repositories scanned", "Last scan" }));
                    Assert.That(links.Select(link => TextOf(link.QuerySelector(".value")!)), Is.EqualTo(new[] { "57", "5", "21", "6", "13 h ago" }));
                    Assert.That(TextOf(links[0].QuerySelector(".line")!), Is.EqualTo("across 5 of 6 repositories"));
                    Assert.That(links[1].QuerySelector("fluent-badge.severity-critical")?.TextContent.Trim(), Is.EqualTo("Critical"));
                    Assert.That(links[2].QuerySelector("fluent-badge.severity-high")?.TextContent.Trim(), Is.EqualTo("High"));
                    Assert.That(links[0].QuerySelector("fluent-badge"), Is.Null);
                    Assert.That(links[4].QuerySelector(".line fluent-badge.status-completed")?.TextContent.Trim(), Is.EqualTo("Completed"));
                    Assert.That(TextOf(links[4].QuerySelector(".line")!), Is.EqualTo("Completed victim-repo · Kudos Wall · a94e21f6"));
                    Assert.That(TextOf(links[4].QuerySelector("fluent-tooltip")!), Is.EqualTo("2026-10-15 22:37 UTC"));
                    Assert.That(links[4].QuerySelector("fluent-tooltip")?.GetAttribute("anchor"), Is.EqualTo(links[4].QuerySelector(".value")?.Id));
                }
            }
        }

        // HomeLoading.dc.html: five cards, each three shimmering bars, and nothing to follow yet (decision 30)
        [Test]
        public void Render_Null_DrawsFiveLoadingCards()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<StatCards> cards = context.Render<StatCards>(parameters => parameters.Add(component => component.Cards, null));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(cards.FindAll(".stat-card"), Has.Count.EqualTo(5));
                    Assert.That(cards.FindAll(".stat-card"), Has.All.Matches<IElement>(card => card.QuerySelectorAll(".fluent-skeleton").Length == 3));
                    Assert.That(cards.FindAll("a"), Is.Empty);
                }
            }
        }

        // A plain link, so Enter follows it once, a middle click opens a new tab, and it works before the circuit connects
        // (Issue 6 plan, Review Focus 5)
        [Test]
        public void Render_LinksHaveNoClickHandlers()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<StatCards> cards = context.Render<StatCards>(parameters => parameters
                    .Add(component => component.Cards, HomeFigures.Cards(SampleHome.Local(), SampleHome.Now)));

                Assert.That(cards.FindAll("a"), Has.Count.EqualTo(5));
                Assert.That(LinkHandlers.In(cards), Is.Empty);
            }
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
