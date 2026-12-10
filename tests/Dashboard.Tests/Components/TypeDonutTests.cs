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
    // Open findings by type, an inline SVG ring with no chart library (DASH-ADR-003): a slice per type above zero for the
    // mouse, out of the Tab order and hidden from screen readers, the legend rows the way in for the keyboard, the total in
    // the centre, and the spinner while the first read runs (Issue 6 design, decisions 17 to 23 and 30)
    [TestFixture]
    public class TypeDonutTests
    {
        [Test]
        public void Render_DrawsTheTrackAndADrawnSliceForEachTypeAboveZero()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Of(0, 19, 10, SampleHome.Repository(4, null, high: 29)));

                IReadOnlyList<IElement> slices = donut.FindAll("svg a.slice");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(donut.Find("section").GetAttribute("aria-label"), Is.EqualTo("Open findings by type"));
                    Assert.That(TextOf(donut.Find("h2")), Is.EqualTo("Open findings by type"));
                    Assert.That(TextOf(donut.Find(".caption")), Is.EqualTo("Click a slice or a label to filter Findings."));
                    Assert.That(donut.FindAll("svg circle.track"), Has.Count.EqualTo(1));
                    Assert.That(slices.Select(slice => slice.GetAttribute("href")), Is.EqualTo(new[] { "/findings?type=Package", "/findings?type=CodePattern" }));
                    Assert.That(slices.Select(slice => slice.ClassList.Contains("type-package") || slice.ClassList.Contains("type-code-pattern")), Has.All.True);
                    // The package slice: 19 of 29 of the ring less its gap, from 12 o'clock
                    Assert.That(slices[0].QuerySelector("circle")?.GetAttribute("stroke-dasharray"), Is.EqualTo("286.1599 153.6631"));
                    Assert.That(slices[0].QuerySelector("circle")?.GetAttribute("stroke-dashoffset"), Is.EqualTo("0"));
                    Assert.That(slices[1].QuerySelector("circle")?.GetAttribute("stroke-dashoffset"), Is.EqualTo("-288.1599"));
                }
            }
        }

        // The mouse's targets only: the legend rows are the keyboard's and the screen reader's (decision 19)
        [Test]
        public void Render_SlicesAreOutOfTheTabOrderAndHidden()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Local());

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(donut.Find("svg").GetAttribute("aria-hidden"), Is.EqualTo("true"));
                    Assert.That(donut.FindAll("svg a.slice"), Has.Count.EqualTo(3));
                    Assert.That(donut.FindAll("svg a.slice").Select(slice => slice.GetAttribute("tabindex")), Has.All.EqualTo("-1"));
                }
            }
        }

        [Test]
        public void Render_LegendRowsLinkToEachType_WithTheirNames()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Local());

                IReadOnlyList<IElement> rows = donut.FindAll("a.legend-row");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(rows.Select(row => row.GetAttribute("href")), Is.EqualTo(new[] { "/findings?type=Secret", "/findings?type=Package", "/findings?type=CodePattern" }));
                    Assert.That(rows.Select(row => row.GetAttribute("aria-label")), Is.EqualTo(new[] { "Secrets: 28 of 57 open findings", "Packages: 19 of 57 open findings", "Code patterns: 10 of 57 open findings" }));
                    Assert.That(rows.Select(row => TextOf(row)), Is.EqualTo(new[] { "Secrets 28", "Packages 19", "Code patterns 10" }));
                    Assert.That(rows.Select(row => row.QuerySelector(".swatch") is not null && row.QuerySelector("svg") is not null), Has.All.True);
                }
            }
        }

        // Rows at 0 are kept, so the order is learned, and nothing open is the grey ring with 0 in the centre (decisions 20
        // and 23)
        [Test]
        public void Render_KeepsLegendRowsAtZero()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Of(0, 0, 0, SampleHome.Repository(4, null)));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(donut.FindAll("a.legend-row").Select(row => TextOf(row)), Is.EqualTo(new[] { "Secrets 0", "Packages 0", "Code patterns 0" }));
                    Assert.That(donut.FindAll("svg a.slice"), Is.Empty);
                    Assert.That(donut.FindAll("svg circle.track"), Has.Count.EqualTo(1));
                    Assert.That(TextOf(donut.Find("svg text.centre-total")), Is.EqualTo("0"));
                }
            }
        }

        [Test]
        public void Render_CentreShowsTheTotal()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Local());

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(donut.Find("svg text.centre-total")), Is.EqualTo("57"));
                    Assert.That(TextOf(donut.Find("svg text.centre-label")), Is.EqualTo("open"));
                }
            }
        }

        // One tooltip per drawn slice, with its share rounded to a whole number. Fluent's tooltip cannot place itself against
        // an SVG element, so the slice carries an SVG title, as the design allows (decision 22).
        [Test]
        public void Render_SliceTooltips()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Local());

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(donut.Find("svg a.slice.type-package").Id, Is.EqualTo("donut-package"));
                    Assert.That(donut.Find("svg a.slice.type-package > title").TextContent, Is.EqualTo("Packages · 19 of 57 (33%)\nClick to filter Findings by type"));
                    Assert.That(donut.FindAll("svg a.slice > title"), Has.Count.EqualTo(3));
                    Assert.That(donut.FindAll("fluent-tooltip"), Is.Empty);
                }
            }
        }

        // The colours come from tokens.css through the stylesheet, never written into the markup (Issue 2 design, decision 7)
        [Test]
        public void Render_UsesNoHexColour()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Local());

                Assert.That(Regex.IsMatch(donut.Markup, "#[0-9A-Fa-f]{3,8}\\b"), Is.False);
            }
        }

        // HomeLoading.dc.html: the heading stays, with the spinner, and no ring or legend (decision 30)
        [Test]
        public void Render_Null_DrawsTheSpinner()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = context.Render<TypeDonut>(parameters => parameters.Add(component => component.Donut, null));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(donut.Find("h2")), Is.EqualTo("Open findings by type"));
                    Assert.That(donut.FindAll("fluent-spinner"), Has.Count.EqualTo(1));
                    Assert.That(donut.FindAll("svg, a.legend-row"), Is.Empty);
                }
            }
        }

        [Test]
        public void Render_LinksHaveNoClickHandlers()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<TypeDonut> donut = Rendered(context, SampleHome.Local());

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(donut.FindAll("a"), Has.Count.EqualTo(6));
                    Assert.That(LinkHandlers.In(donut), Is.Empty);
                }
            }
        }

        private static IRenderedComponent<TypeDonut> Rendered(BunitContext context, Dashboard.Data.HomeOverview overview)
        {
            return context.Render<TypeDonut>(parameters => parameters.Add(component => component.Donut, HomeFigures.Donut(overview)));
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
