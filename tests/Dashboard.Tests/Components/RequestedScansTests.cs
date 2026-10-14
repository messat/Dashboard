using System;
using System.Collections.Generic;
using Dashboard.Components.Pages;
using Dashboard.Data;
using Dashboard.Tests.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // Requested, held by the page for the person who clicked: it ends when the scanner's scan run appears, by its Id or
    // as Running, and gives up after 2 minutes (Issue 3 design, decisions 3 to 5)
    [TestFixture]
    public class RequestedScansTests
    {
        private static readonly DateTimeOffset ClickedAt = new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);

        private static readonly LatestScan CompletedRun = new LatestScan(40, ScanRunStatus.Completed, new DateTime(2026, 10, 14, 5, 0, 0, DateTimeKind.Utc));

        // Row 4, ProblemApp, as the grid had it at the click: its latest run 40, Completed
        private static readonly Repository Row = SampleRepositories.WithId(4);

        [Test]
        public void Start_MarksTheRepositoryRequestedAtTheClick()
        {
            RequestedScans requested = new RequestedScans();

            requested.Start(Row.Id, CompletedRun.Id, ClickedAt);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(requested.IsRequested(Row.Id), Is.True);
                Assert.That(requested.RequestedAt(Row.Id), Is.EqualTo(ClickedAt));
                Assert.That(requested.IsRequested(1), Is.False);
                Assert.That(requested.RequestedAt(1), Is.Null);
            }
        }

        // The scanner's run for the request: a newest run with another Id (decision 5)
        [Test]
        public void Update_ANewScanRunId_EndsIt()
        {
            RequestedScans requested = new RequestedScans();
            requested.Start(Row.Id, CompletedRun.Id, ClickedAt);

            IReadOnlyList<int> gaveUp = requested.Update(RowsWith(CompletedRun with { Id = 41 }), ClickedAt.AddSeconds(10));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(gaveUp, Is.Empty);
                Assert.That(requested.IsRequested(Row.Id), Is.False);
                Assert.That(requested.RequestedAt(Row.Id), Is.Null);
            }
        }

        // The run at the click, now Running, as the nightly job's would be: the scanner skips the request anyway
        // (decision 5, RepoScanner ADR-027)
        [Test]
        public void Update_ARunningLatestScan_EndsIt()
        {
            RequestedScans requested = new RequestedScans();
            requested.Start(Row.Id, CompletedRun.Id, ClickedAt);

            IReadOnlyList<int> gaveUp = requested.Update(RowsWith(CompletedRun with { Status = ScanRunStatus.Running }), ClickedAt.AddSeconds(10));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(gaveUp, Is.Empty);
                Assert.That(requested.IsRequested(Row.Id), Is.False);
            }
        }

        [Test]
        public void Update_TheSameScanRun_KeepsIt()
        {
            RequestedScans requested = new RequestedScans();
            requested.Start(Row.Id, CompletedRun.Id, ClickedAt);

            IReadOnlyList<int> gaveUp = requested.Update(RowsWith(CompletedRun), ClickedAt.AddSeconds(10));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(gaveUp, Is.Empty);
                Assert.That(requested.IsRequested(Row.Id), Is.True);
                Assert.That(requested.RequestedAt(Row.Id), Is.EqualTo(ClickedAt));
            }
        }

        // A repository with no run at the click: its first run ends it (decision 5)
        [Test]
        public void Update_AFirstScanForANeverScannedRow_EndsIt()
        {
            RequestedScans requested = new RequestedScans();
            requested.Start(Row.Id, latestScanIdAtClick: null, ClickedAt);

            IReadOnlyList<int> stillNone = requested.Update(RowsWith(latestScan: null), ClickedAt.AddSeconds(10));
            bool keptWhileNone = requested.IsRequested(Row.Id);
            IReadOnlyList<int> gaveUp = requested.Update(RowsWith(CompletedRun with { Status = ScanRunStatus.Completed }), ClickedAt.AddSeconds(20));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(stillNone, Is.Empty);
                Assert.That(keptWhileNone, Is.True);
                Assert.That(gaveUp, Is.Empty);
                Assert.That(requested.IsRequested(Row.Id), Is.False);
            }
        }

        // After 2 minutes with no new run the row goes back to the database's state, and the page says so once
        // (decision 4)
        [Test]
        public void Update_AtTwoMinutes_GivesUpOnceAndForgetsIt()
        {
            RequestedScans requested = new RequestedScans();
            requested.Start(Row.Id, CompletedRun.Id, ClickedAt);

            IReadOnlyList<int> atOneFiftyNine = requested.Update(RowsWith(CompletedRun), ClickedAt + RequestedScans.GiveUpAfter - TimeSpan.FromSeconds(1));
            bool keptAtOneFiftyNine = requested.IsRequested(Row.Id);
            IReadOnlyList<int> atTwo = requested.Update(RowsWith(CompletedRun), ClickedAt + RequestedScans.GiveUpAfter);
            IReadOnlyList<int> later = requested.Update(RowsWith(CompletedRun), ClickedAt + RequestedScans.GiveUpAfter + TimeSpan.FromSeconds(10));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(RequestedScans.GiveUpAfter, Is.EqualTo(TimeSpan.FromMinutes(2)));
                Assert.That(atOneFiftyNine, Is.Empty);
                Assert.That(keptAtOneFiftyNine, Is.True);
                Assert.That(atTwo, Is.EqualTo(new[] { Row.Id }));
                Assert.That(requested.IsRequested(Row.Id), Is.False);
                Assert.That(later, Is.Empty);
            }
        }

        // Each repository's request is its own: one giving up or ending leaves the other (Issue 3 plan, Review Focus 4)
        [Test]
        public void Update_TwoRequests_EndAndGiveUpApart()
        {
            RequestedScans requested = new RequestedScans();
            requested.Start(Row.Id, CompletedRun.Id, ClickedAt);
            requested.Start(2, CompletedRun.Id, ClickedAt.AddSeconds(30));
            IReadOnlyList<RepositorySummary> rows = new[]
            {
                SampleRepositories.Summary(Row, CompletedRun),
                SampleRepositories.Summary(SampleRepositories.WithId(2), CompletedRun)
            };

            IReadOnlyList<int> gaveUp = requested.Update(rows, ClickedAt + RequestedScans.GiveUpAfter);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(gaveUp, Is.EqualTo(new[] { Row.Id }));
                Assert.That(requested.IsRequested(Row.Id), Is.False);
                Assert.That(requested.IsRequested(2), Is.True);
            }
        }

        // A repository gone from the list has no row to show Requested on, so its request is forgotten without a bar
        [Test]
        public void Update_ARowNoLongerListed_ForgetsItQuietly()
        {
            RequestedScans requested = new RequestedScans();
            requested.Start(Row.Id, CompletedRun.Id, ClickedAt);

            IReadOnlyList<int> gaveUp = requested.Update(Array.Empty<RepositorySummary>(), ClickedAt + RequestedScans.GiveUpAfter);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(gaveUp, Is.Empty);
                Assert.That(requested.IsRequested(Row.Id), Is.False);
            }
        }

        // The list as a re-read finds it: Row with this latest scan
        private static IReadOnlyList<RepositorySummary> RowsWith(LatestScan? latestScan)
        {
            return new[] { SampleRepositories.Summary(Row, latestScan) };
        }
    }
}
