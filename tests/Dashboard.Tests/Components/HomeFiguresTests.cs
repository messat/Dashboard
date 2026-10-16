using System;
using System.Collections.Generic;
using System.Linq;
using Dashboard.Components.Overview;
using Dashboard.Data;
using Dashboard.Tests.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // What Home draws, worked out from one read and "now" without rendering anything: the cards, and in later tasks the
    // bars, the donut's arcs and the Needs attention lines (Issue 6 design, decision 33)
    [TestFixture]
    public class HomeFiguresTests
    {
        private static readonly DateTimeOffset Now = SampleHome.Now;

        // The local database's figures, card by card, with the links the n-home note gives them (decision 8)
        [Test]
        public void Cards_GiveEachValueLineAndLink()
        {
            IReadOnlyList<StatCard> cards = HomeFigures.Cards(SampleHome.Local(), Now);

            Assert.That(cards, Is.EqualTo(new[]
            {
                new StatCard("Open findings", "57", null, null, null, "across 5 of 6 repositories", "/findings"),
                new StatCard("Critical", "5", null, Severity.Critical, null, "in 3 repositories", "/findings?severity=Critical"),
                new StatCard("High", "21", null, Severity.High, null, "in 4 repositories", "/findings?severity=High"),
                new StatCard("Repositories scanned", "6", null, null, null, "No failed or stale scans", "/repositories"),
                new StatCard("Last scan", "13 h ago", "2026-10-15 22:37 UTC", null, ScanRunStatus.Completed, "victim-repo · Kudos Wall · a94e21f6", "/scans")
            }));
        }

        [Test]
        public void Cards_OpenFindings_Wording()
        {
            HomeOverview one = SampleHome.Of(0, 0, 1, SampleHome.Repository(4, null, high: 1));
            HomeOverview none = SampleHome.Of(0, 0, 0, SampleHome.Repository(4, null), SampleHome.Repository(5, null));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Card(SampleHome.Local(), "Open findings").Line, Is.EqualTo("across 5 of 6 repositories"));
                Assert.That(Card(one, "Open findings").Line, Is.EqualTo("across 1 of 1 repository"));
                Assert.That(Card(none, "Open findings").Line, Is.EqualTo("Nothing open"));
                Assert.That(Card(none, "Open findings").Value, Is.EqualTo("0"));
            }
        }

        [Test]
        public void Cards_CriticalAndHigh_Wording()
        {
            HomeOverview overview = SampleHome.Of(0, 0, 3,
                SampleHome.Repository(4, null, critical: 2),
                SampleHome.Repository(5, null, critical: 1),
                SampleHome.Repository(6, null));
            HomeOverview oneHigh = SampleHome.Of(0, 0, 4, SampleHome.Repository(4, null, high: 4), SampleHome.Repository(5, null));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Card(overview, "Critical").Line, Is.EqualTo("in 2 repositories"));
                Assert.That(Card(overview, "High").Line, Is.EqualTo("None open"));
                Assert.That(Card(oneHigh, "High").Line, Is.EqualTo("in 1 repository"));
                Assert.That(Card(oneHigh, "High").Value, Is.EqualTo("4"));
            }
        }

        // Failed is the newest run's status; stale is a newest run 7 days old or more, or none (decision 24)
        [Test]
        public void Cards_RepositoriesScanned_Wording()
        {
            DateTime fresh = new DateTime(2026, 10, 15, 2, 0, 0);
            DateTime old = new DateTime(2026, 10, 1, 2, 0, 0);
            HomeOverview oneEach = SampleHome.Of(0, 0, 0,
                SampleHome.Repository(4, new LatestScan(1, ScanRunStatus.Failed, fresh)),
                SampleHome.Repository(5, new LatestScan(2, ScanRunStatus.Completed, old)));
            HomeOverview twoFailed = SampleHome.Of(0, 0, 0,
                SampleHome.Repository(4, new LatestScan(1, ScanRunStatus.Failed, fresh)),
                SampleHome.Repository(5, new LatestScan(2, ScanRunStatus.Failed, fresh)));
            HomeOverview threeStale = SampleHome.Of(0, 0, 0,
                SampleHome.Repository(3, null),
                SampleHome.Repository(4, new LatestScan(1, ScanRunStatus.Completed, old)),
                SampleHome.Repository(5, new LatestScan(2, ScanRunStatus.PartiallyCompleted, old)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Card(oneEach, "Repositories scanned").Line, Is.EqualTo("1 failed its last scan · 1 stale"));
                Assert.That(Card(twoFailed, "Repositories scanned").Line, Is.EqualTo("2 failed their last scan"));
                Assert.That(Card(threeStale, "Repositories scanned").Line, Is.EqualTo("3 stale"));
                Assert.That(Card(threeStale, "Repositories scanned").Value, Is.EqualTo("3"));
                Assert.That(Card(SampleHome.Local(), "Repositories scanned").Line, Is.EqualTo("No failed or stale scans"));
            }
        }

        // The newest start across every repository, then the highest Id on a tie, with that run's status and repository
        [Test]
        public void Cards_LastScan_IsTheNewestRunAcrossRepositories()
        {
            DateTime started = new DateTime(2026, 10, 16, 11, 29, 0);
            HomeOverview overview = SampleHome.Of(0, 0, 0,
                SampleHome.Repository(4, new LatestScan(30, ScanRunStatus.Completed, started)),
                SampleHome.Repository(5, new LatestScan(31, ScanRunStatus.Running, started)),
                SampleHome.Repository(6, new LatestScan(29, ScanRunStatus.Failed, new DateTime(2026, 10, 16, 2, 0, 0))));

            StatCard lastScan = Card(overview, "Last scan");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(lastScan.Value, Is.EqualTo("31 min ago"));
                Assert.That(lastScan.ValueTooltip, Is.EqualTo("2026-10-16 11:29 UTC"));
                Assert.That(lastScan.ScanStatus, Is.EqualTo(ScanRunStatus.Running));
                Assert.That(lastScan.Line, Is.EqualTo("DynamicsWorkbench · Kudos Wall"));
            }
        }

        [Test]
        public void Cards_LastScan_WithNoRun_IsNever()
        {
            StatCard lastScan = Card(SampleHome.Of(0, 0, 0, SampleHome.Repository(4, null)), "Last scan");

            Assert.That(lastScan, Is.EqualTo(new StatCard("Last scan", "Never", null, null, null, "No scan has run yet", "/scans")));
        }

        // A scanner whose clock runs ahead of the dashboard's stamps a run after now (Issue 6 plan, Review Focus 3)
        [Test]
        public void Cards_WithARunStartingAfterNow_SaysJustNow()
        {
            HomeOverview overview = SampleHome.Of(0, 0, 0, SampleHome.Repository(4, new LatestScan(1, ScanRunStatus.Running, new DateTime(2026, 10, 16, 12, 3, 0))));

            Assert.That(Card(overview, "Last scan").Value, Is.EqualTo("just now"));
        }

        // Most Critical first, then High, Medium and Low, then Repositories' order: name, project, Azure DevOps ID (decision 12)
        [Test]
        public void Bars_OrderByCriticalThenHighMediumLow_ThenName()
        {
            RepositorySummary otherProject = new RepositorySummary(7, Guid.Parse("00000000-0000-0000-0000-000000000007"), "Alpha", "victim-repo", "main", null, 2, 8, 3, 1);
            HomeOverview overview = SampleHome.Of(28, 19, 10,
                SampleHome.Local().Repositories.Append(otherProject).ToArray());

            BarChart chart = HomeFigures.Bars(overview);

            // victim-repo in Alpha before Kudos Wall, then the two Kudos Wall twins by Azure DevOps ID, 36c582af before a94e21f6
            Assert.That(chart.Rows.Select(row => row.RepositoryId), Is.EqualTo(new[] { 7, 6, 1, 4, 5, 3, 2 }));
        }

        // A segment is its count over the largest repository's total, so the largest bar fills the row (decision 14)
        [Test]
        public void Bars_PercentIsOfTheLargestTotal()
        {
            HomeOverview overview = SampleHome.Of(0, 0, 12, SampleHome.Repository(4, null, 2, 5, 3, 1), SampleHome.Repository(5, null, critical: 1));

            BarChart chart = HomeFigures.Bars(overview);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(chart.Rows[0].Segments.Select(segment => segment.Percent), Is.EqualTo(new[] { 18.18, 45.45, 27.27, 9.09 }).Within(0.01));
                Assert.That(chart.Rows[0].Total, Is.EqualTo(11));
                Assert.That(chart.Rows[1].Segments.Single().Percent, Is.EqualTo(9.09).Within(0.01));
            }
        }

        [Test]
        public void Bars_LeaveOutZeroSegments()
        {
            BarChart chart = HomeFigures.Bars(SampleHome.Of(0, 0, 3, SampleHome.Repository(4, null, critical: 1, low: 2)));

            Assert.That(chart.Rows.Single().Segments.Select(segment => segment.Severity), Is.EqualTo(new[] { Severity.Critical, Severity.Low }));
        }

        // The largest total is 0, so a width of count over largest would be NaN (Issue 6 plan, Review Focus 1)
        [Test]
        public void Bars_WhenNothingIsOpenAnywhere_DrawsNoSegments()
        {
            BarChart chart = HomeFigures.Bars(SampleHome.Of(0, 0, 0, SampleHome.Repository(4, null), SampleHome.Repository(5, null)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(chart.Rows, Has.Count.EqualTo(2));
                Assert.That(chart.Rows.SelectMany(row => row.Segments), Is.Empty);
                Assert.That(chart.Rows.Select(row => row.Total), Is.EqualTo(new[] { 0, 0 }));
            }
        }

        [Test]
        public void Bars_LegendKeepsZeroTotals()
        {
            BarChart local = HomeFigures.Bars(SampleHome.Local());
            BarChart highOnly = HomeFigures.Bars(SampleHome.Of(0, 0, 3, SampleHome.Repository(4, null, high: 3)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(local.Legend, Is.EqualTo(new[] { new SeverityTotal(Severity.Critical, 5), new SeverityTotal(Severity.High, 21), new SeverityTotal(Severity.Medium, 24), new SeverityTotal(Severity.Low, 7) }));
                Assert.That(highOnly.Legend, Is.EqualTo(new[] { new SeverityTotal(Severity.Critical, 0), new SeverityTotal(Severity.High, 3), new SeverityTotal(Severity.Medium, 0), new SeverityTotal(Severity.Low, 0) }));
            }
        }

        // Each segment named for screen readers with the repository's project line, a twin's ID included, and its own link
        [Test]
        public void Bars_SegmentLabels()
        {
            BarChart chart = HomeFigures.Bars(SampleHome.Local());

            BarRow victimRepo = chart.Rows.Single(row => row.RepositoryId == 1);
            BarRow problemApp = chart.Rows.Single(row => row.RepositoryId == 4);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(victimRepo.ProjectLine, Is.EqualTo("Kudos Wall · a94e21f6"));
                Assert.That(victimRepo.Href, Is.EqualTo("/findings?repo=1"));
                Assert.That(victimRepo.Segments[1].Label, Is.EqualTo("victim-repo, Kudos Wall · a94e21f6, High: 8 open findings"));
                Assert.That(victimRepo.Segments[1].Href, Is.EqualTo("/findings?repo=1&severity=High"));
                Assert.That(problemApp.Segments[0].Label, Is.EqualTo("ProblemApp, Kudos Wall, Critical: 1 open finding"));
            }
        }

        private static StatCard Card(HomeOverview overview, string label)
        {
            return HomeFigures.Cards(overview, Now).Single(card => card.Label == label);
        }
    }
}
