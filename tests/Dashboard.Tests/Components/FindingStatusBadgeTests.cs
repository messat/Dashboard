using System;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Shared;
using Dashboard.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The status badge the Findings page draws for a finding's state, and the finding's own page will: Open in an outline,
    // Suppressed neutral with its date when it has one, Resolved green, each in its own class (Issue 5 design, decisions 9
    // and 21)
    [TestFixture]
    public class FindingStatusBadgeTests
    {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

        // The until date is the chosen day at 00:00 UTC, as the database gives it back with no Kind (decision 40)
        [TestCase(FindingState.Open, null, "Open", "finding-open")]
        [TestCase(FindingState.Suppressed, "2026-11-12", "Suppressed · until 12 Nov", "finding-suppressed")]
        [TestCase(FindingState.Suppressed, null, "Suppressed", "finding-suppressed")]
        [TestCase(FindingState.Resolved, null, "Resolved", "finding-resolved")]
        public void Render_ShowsEachState(FindingState state, string? until, string expectedText, string expectedClass)
        {
            using (BunitContext context = Context())
            {
                IRenderedComponent<FindingStatusBadge> badge = Render(context, state, until);

                IElement element = badge.Find("span.finding-status > fluent-badge");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Regex.Replace(element.TextContent, @"\s+", " ").Trim(), Is.EqualTo(expectedText));
                    Assert.That(element.ClassName, Is.EqualTo(expectedClass));
                }
            }
        }

        // An expired false positive is Open by decision 9, and keeps the date it was stored with: the badge says Open and
        // nothing of the date (decision 21)
        [Test]
        public void Render_AnExpiredFalsePositive_ShowsOpenWithoutItsDate()
        {
            using (BunitContext context = Context())
            {
                IRenderedComponent<FindingStatusBadge> badge = Render(context, FindingState.Open, "2026-10-01");

                IElement element = badge.Find("span.finding-status > fluent-badge");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Regex.Replace(element.TextContent, @"\s+", " ").Trim(), Is.EqualTo("Open"));
                    Assert.That(element.ClassName, Is.EqualTo("finding-open"));
                }
            }
        }

        // The date takes the year when it is not this year's, as every short date does
        [Test]
        public void Render_ASuppressedUntilAnotherYear_ShowsTheYear()
        {
            using (BunitContext context = Context())
            {
                IRenderedComponent<FindingStatusBadge> badge = Render(context, FindingState.Suppressed, "2027-01-12");

                Assert.That(Regex.Replace(badge.Find("fluent-badge").TextContent, @"\s+", " ").Trim(), Is.EqualTo("Suppressed · until 12 Jan 2027"));
            }
        }

        // The badge's own clock, so "this year" is the page's and a test's, never the machine's
        private static BunitContext Context()
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            return context;
        }

        private static IRenderedComponent<FindingStatusBadge> Render(BunitContext context, FindingState state, string? until)
        {
            DateTime? untilUtc = until is null ? null : DateTime.SpecifyKind(DateTime.Parse(until, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Unspecified);
            return context.Render<FindingStatusBadge>(parameters => parameters
                .Add(component => component.State, state)
                .Add(component => component.SuppressedUntilUtc, untilUtc));
        }
    }
}
