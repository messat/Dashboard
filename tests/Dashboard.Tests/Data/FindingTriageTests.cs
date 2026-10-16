using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The three triage writes on SQLite: each one conditional update of the finding and its event, in one transaction, with the
    // tester's name, only while the finding is still in the state the page showed, and every outcome logged once. Mark false
    // positive and Mark resolved apply to an Open finding by decision 9's rule, Reopen to a Suppressed or Resolved one (Issue 5
    // design, decisions 2, 4, 9, 40 to 43 and 46; Issue 5 plan, Review Focus 3)
    [TestFixture]
    public class FindingTriageTests
    {
        // The clock every test reads: the state of a false positive is judged against it, and the event is stamped with it
        private static readonly DateTime Now = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);

        // Two weeks ahead, the day the dialog starts on, at 00:00 UTC (decision 40)
        private static readonly DateTime Until = new DateTime(2026, 10, 29, 0, 0, 0, DateTimeKind.Utc);

        private const string Reason = "Only runs against the test database";

        // The reason as a person might leave it, with spaces and a line break around it
        private const string UntrimmedReason = "  Only runs against the test database \n ";

        // The state, the trimmed reason, the day it ends and the name, on this finding and no other (decision 40)
        [Test]
        public async Task MarkFalsePositive_SavesTheStateReasonDateAndName()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4), SampleFindings.Make(8, 4));

                TriageOutcome outcome = await Triage(database, out _).MarkFalsePositiveAsync(7, UntrimmedReason, Until, CancellationToken.None);

                Finding marked = Read(database, 7);
                Finding other = Read(database, 8);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(marked.Status, Is.EqualTo(FindingStatus.Suppressed));
                    Assert.That(marked.SuppressionReason, Is.EqualTo(Reason));
                    Assert.That(marked.SuppressedUntilUtc, Is.EqualTo(Until));
                    Assert.That(marked.SuppressedBy, Is.EqualTo(FakeTriageActor.TesterName));
                    Assert.That(database.Scalar("SELECT Status FROM Findings WHERE Id = 7"), Is.EqualTo("Suppressed"));

                    Assert.That(other.Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(other.SuppressionReason, Is.Null);
                    Assert.That(other.SuppressedBy, Is.Null);
                }
            }
        }

        // The event that makes it the finding's history: Suppressed, by the tester, with the reason as its detail, at the
        // clock's now, and no scan run, since no scan caused it (decision 40)
        [Test]
        public async Task MarkFalsePositive_AddsASuppressedEventWithTheReason()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));

                await Triage(database, out _).MarkFalsePositiveAsync(7, UntrimmedReason, Until, CancellationToken.None);

                FindingEvent added = Events(database).Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(added.FindingId, Is.EqualTo(7));
                    Assert.That(added.EventType, Is.EqualTo(FindingEventType.Suppressed));
                    Assert.That(added.Actor, Is.EqualTo(FakeTriageActor.TesterName));
                    Assert.That(added.Detail, Is.EqualTo(Reason));
                    Assert.That(added.ScanRunId, Is.Null);
                    Assert.That(added.OccurredUtc, Is.EqualTo(Now));
                }
            }
        }

        // No date is a false positive for good, until someone reopens it (RepoScanner ADR-019)
        [Test]
        public async Task MarkFalsePositive_WithNoDate_IsPermanent()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));

                TriageOutcome outcome = await Triage(database, out _).MarkFalsePositiveAsync(7, Reason, null, CancellationToken.None);

                Finding marked = Read(database, 7);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(marked.Status, Is.EqualTo(FindingStatus.Suppressed));
                    Assert.That(marked.SuppressedUntilUtc, Is.Null);
                    Assert.That(FindingStates.Of(marked.Status, marked.SuppressedUntilUtc, Now), Is.EqualTo(FindingState.Suppressed));
                }
            }
        }

        // A false positive whose date has passed is Open by decision 9, though still Suppressed in the database until the next
        // scan, so it can be marked again: with the new reason, date and name, and a second event. A date exactly now has passed
        // too, as in RepoScanner's reconciliation rule 6.
        [TestCase(2026, 10, 14, 0)]
        [TestCase(2026, 10, 15, 12)]
        public async Task MarkFalsePositive_OfAnExpiredFalsePositive_Saves(int year, int month, int day, int hour)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding expired = SampleFindings.Make(7, 4, status: FindingStatus.Suppressed);
                expired.SuppressedUntilUtc = new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Utc);
                expired.SuppressedBy = "alice";
                expired.SuppressionReason = "Waiting for the fix to ship";
                SampleFindings.Insert(database, expired);

                TriageOutcome outcome = await Triage(database, out _).MarkFalsePositiveAsync(7, Reason, Until, CancellationToken.None);

                Finding marked = Read(database, 7);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(marked.Status, Is.EqualTo(FindingStatus.Suppressed));
                    Assert.That(marked.SuppressionReason, Is.EqualTo(Reason));
                    Assert.That(marked.SuppressedUntilUtc, Is.EqualTo(Until));
                    Assert.That(marked.SuppressedBy, Is.EqualTo(FakeTriageActor.TesterName));
                    Assert.That(Events(database).Select(added => added.EventType), Is.EqualTo(new[] { FindingEventType.Suppressed }));
                }
            }
        }

        // One Information line for the saved change, naming the finding and who made it (decision 46)
        [Test]
        public async Task MarkFalsePositive_Saved_LogsOnce()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));

                await Triage(database, out FakeLogger<FindingTriage> logger).MarkFalsePositiveAsync(7, Reason, Until, CancellationToken.None);

                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Information));
                    Assert.That(line.Message, Is.EqualTo("Finding 7 marked false positive by tester"));
                    Assert.That(line.GetStructuredStateValue("FindingId"), Is.EqualTo("7"));
                    Assert.That(line.GetStructuredStateValue("Actor"), Is.EqualTo(FakeTriageActor.TesterName));
                    Assert.That(line.Exception, Is.Null);
                }
            }
        }

        // The page showed it Open, but by the time of the save it is a false positive, one with a date still to come, or
        // resolved: the update matches no row, so nothing is saved, no event is added, and the changed line is logged
        // (decisions 4, 41 and 46)
        [TestCase(FindingStatus.Suppressed, null)]
        [TestCase(FindingStatus.Suppressed, "2026-11-12")]
        [TestCase(FindingStatus.Resolved, null)]
        public async Task MarkFalsePositive_WhenSuppressedOrResolved_IsChangedAndSavesNothing(FindingStatus status, string? until)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding changed = SampleFindings.Make(7, 4, status: status);
                if (status == FindingStatus.Suppressed)
                {
                    changed.SuppressedUntilUtc = until is null ? null : DateTime.SpecifyKind(DateTime.Parse(until, CultureInfo.InvariantCulture), DateTimeKind.Utc);
                    changed.SuppressedBy = "alice";
                    changed.SuppressionReason = "Waiting for the fix to ship";
                }
                else
                {
                    changed.ResolvedUtc = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc);
                }

                SampleFindings.Insert(database, changed);

                TriageOutcome outcome = await Triage(database, out FakeLogger<FindingTriage> logger).MarkFalsePositiveAsync(7, Reason, Until, CancellationToken.None);

                Finding unchanged = Read(database, 7);
                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Changed));
                    Assert.That(unchanged.Status, Is.EqualTo(status));
                    Assert.That(unchanged.SuppressionReason, Is.EqualTo(changed.SuppressionReason));
                    Assert.That(unchanged.SuppressedUntilUtc, Is.EqualTo(changed.SuppressedUntilUtc));
                    Assert.That(unchanged.SuppressedBy, Is.EqualTo(changed.SuppressedBy));
                    Assert.That(Events(database), Is.Empty);
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Information));
                    Assert.That(line.Message, Is.EqualTo("Finding 7 changed before the change by tester was saved; nothing was saved"));
                    Assert.That(line.GetStructuredStateValue("FindingId"), Is.EqualTo("7"));
                    Assert.That(line.GetStructuredStateValue("Actor"), Is.EqualTo(FakeTriageActor.TesterName));
                }
            }
        }

        // A finding is never deleted, so one that is not there is a page out of date like any other change: Changed, with
        // nothing saved (decision 41)
        [Test]
        public async Task MarkFalsePositive_OfAFindingThatIsNotThere_IsChangedAndSavesNothing()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));

                TriageOutcome outcome = await Triage(database, out _).MarkFalsePositiveAsync(9999, Reason, Until, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Changed));
                    Assert.That(Read(database, 7).Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(Events(database), Is.Empty);
                }
            }
        }

        // The database's constraint lets an empty reason through, so the service refuses a blank one itself, before it so much
        // as makes a context: nothing is read, saved or logged (decisions 7 and 40)
        [TestCase("")]
        [TestCase("   ")]
        [TestCase(" \t\r\n ")]
        [TestCase(null)]
        public void MarkFalsePositive_WithABlankReason_Throws(string? reason)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                CountingFactory factory = new CountingFactory(database.Options);
                FindingTriage triage = new FindingTriage(factory, new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), new FakeLogger<FindingTriage>());

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(async () => await triage.MarkFalsePositiveAsync(7, reason!, Until, CancellationToken.None), Throws.InstanceOf<ArgumentException>());
                    Assert.That(factory.Created, Is.Zero);
                    Assert.That(Read(database, 7).Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(Events(database), Is.Empty);
                }
            }
        }

        // Review Focus 3: a reason over 1000 characters, from a paste or a script around the text area's limit. SQLite does not
        // enforce lengths, so only the service refuses it before SQL Server truncates it or fails: nothing is read or saved.
        [Test]
        public void MarkFalsePositive_WithAReasonOver1000Characters_Throws()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                CountingFactory factory = new CountingFactory(database.Options);
                FindingTriage triage = new FindingTriage(factory, new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), new FakeLogger<FindingTriage>());
                string tooLong = new string('a', 1001);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(async () => await triage.MarkFalsePositiveAsync(7, tooLong, Until, CancellationToken.None), Throws.InstanceOf<ArgumentException>());
                    Assert.That(factory.Created, Is.Zero);
                    Assert.That(Read(database, 7).SuppressionReason, Is.Null);
                    Assert.That(Events(database), Is.Empty);
                }
            }
        }

        // A false positive whose day is now or already gone would be expired the moment it is saved: Open by decision 9, while
        // the toast says Marked false positive. A dialog left open across midnight UTC could send one, so the service refuses a
        // date at or before its now, before it so much as makes a context: nothing is read, saved or logged (decisions 9 and 40)
        [TestCase("2026-10-15T12:00:00")]
        [TestCase("2026-10-15T00:00:00")]
        public void MarkFalsePositive_WithADateAtOrBeforeNow_Throws(string until)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                CountingFactory factory = new CountingFactory(database.Options);
                FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                FindingTriage triage = new FindingTriage(factory, new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);
                DateTime passed = DateTime.SpecifyKind(DateTime.Parse(until, CultureInfo.InvariantCulture), DateTimeKind.Utc);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(async () => await triage.MarkFalsePositiveAsync(7, Reason, passed, CancellationToken.None), Throws.InstanceOf<ArgumentException>());
                    Assert.That(factory.Created, Is.Zero);
                    Assert.That(Read(database, 7).Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(Events(database), Is.Empty);
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // The limit is on the reason as saved, after trimming: 1000 characters with spaces around them fit the column
        [Test]
        public async Task MarkFalsePositive_With1000CharactersAfterTrimming_Saves()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                string longest = new string('a', 1000);

                TriageOutcome outcome = await Triage(database, out _).MarkFalsePositiveAsync(7, "  " + longest + "  ", Until, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(Read(database, 7).SuppressionReason, Is.EqualTo(longest));
                }
            }
        }

        // A database that cannot be opened: the save fails, one Error line names the finding with the exception, and the page
        // is told Failed rather than given the exception (decision 46)
        [Test]
        public async Task MarkFalsePositive_WhenTheDatabaseFails_LogsOnceAndIsFailed()
        {
            string notADatabase = Path.GetTempFileName();
            File.WriteAllText(notADatabase, "This file is not a SQLite database, so opening it as one fails.");
            try
            {
                DbContextOptions<DashboardDbContext> unreadable = new DbContextOptionsBuilder<DashboardDbContext>()
                    .UseSqlite($"Data Source={notADatabase};Pooling=False")
                    .Options;
                FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                FindingTriage triage = new FindingTriage(new TestDbContextFactory(unreadable), new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);

                TriageOutcome outcome = await triage.MarkFalsePositiveAsync(7, Reason, Until, CancellationToken.None);

                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Failed));
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Error));
                    Assert.That(line.Message, Is.EqualTo("Could not save a change to finding 7"));
                    Assert.That(line.GetStructuredStateValue("FindingId"), Is.EqualTo("7"));
                    Assert.That(line.Exception, Is.InstanceOf<DbException>());
                }
            }
            finally
            {
                File.Delete(notADatabase);
            }
        }

        // The finding is updated, then its event cannot be saved: the transaction takes the update back, so a finding is never
        // a false positive without the event that says who and why (decision 40)
        [Test]
        public async Task MarkFalsePositive_WhenTheEventCannotBeSaved_SavesNothing()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                DbContextOptions<DashboardDbContext> failingInsert = new DbContextOptionsBuilder<DashboardDbContext>(database.Options)
                    .AddInterceptors(new FailingEventInsert())
                    .Options;
                FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                FindingTriage triage = new FindingTriage(new TestDbContextFactory(failingInsert), new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);

                TriageOutcome outcome = await triage.MarkFalsePositiveAsync(7, Reason, Until, CancellationToken.None);

                Finding unchanged = Read(database, 7);
                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Failed));
                    Assert.That(unchanged.Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(unchanged.SuppressionReason, Is.Null);
                    Assert.That(unchanged.SuppressedBy, Is.Null);
                    Assert.That(Events(database), Is.Empty);
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Error));
                    Assert.That(line.Message, Is.EqualTo("Could not save a change to finding 7"));
                }
            }
        }

        // The page or the dialog went away: the caller's own cancellation goes through with the caller's token, unlogged, and
        // nothing is saved (decision 46)
        [Test]
        public void MarkFalsePositive_Cancelled_ThrowsAndLogsNothing()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                FindingTriage triage = Triage(database, out FakeLogger<FindingTriage> logger);

                using (CancellationTokenSource leaving = new CancellationTokenSource())
                {
                    leaving.Cancel();

                    OperationCanceledException? cancelled = Assert.CatchAsync<OperationCanceledException>(() => triage.MarkFalsePositiveAsync(7, Reason, Until, leaving.Token));

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(cancelled?.CancellationToken, Is.EqualTo(leaving.Token));
                        Assert.That(logger.Collector.GetSnapshot(), Is.Empty);
                        Assert.That(Read(database, 7).Status, Is.EqualTo(FindingStatus.Open));
                        Assert.That(Events(database), Is.Empty);
                    }
                }
            }
        }

        // Microsoft.Data.SqlClient can report a command the caller cancelled as a SqlException rather than a cancellation: the
        // caller went away, so it goes through as the caller's own cancellation, unlogged, and the transaction is rolled back
        // (decision 46; Issue 3 plan, Review Focus 5)
        [Test]
        public void MarkFalsePositive_CancelledAndReportedAsAnotherError_ThrowsAndLogsNothing()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                using (CancellationTokenSource leaving = new CancellationTokenSource())
                {
                    SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                    DbContextOptions<DashboardDbContext> cancelledUpdate = new DbContextOptionsBuilder<DashboardDbContext>(database.Options)
                        .AddInterceptors(new CancelledUpdate(leaving))
                        .Options;
                    FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                    FindingTriage triage = new FindingTriage(new TestDbContextFactory(cancelledUpdate), new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);

                    OperationCanceledException? cancelled = Assert.CatchAsync<OperationCanceledException>(() => triage.MarkFalsePositiveAsync(7, Reason, Until, leaving.Token));

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(cancelled?.CancellationToken, Is.EqualTo(leaving.Token));
                        Assert.That(cancelled?.InnerException, Is.InstanceOf<InvalidOperationException>());
                        Assert.That(logger.Collector.GetSnapshot(), Is.Empty);
                        Assert.That(Read(database, 7).Status, Is.EqualTo(FindingStatus.Open));
                        Assert.That(Events(database), Is.Empty);
                    }
                }
            }
        }

        // Mark resolved
        // -------------------------------------------------------------------------------------------------------------

        // The status, the time it was resolved and the name's event, on this finding and no other (decision 42)
        [Test]
        public async Task MarkResolved_SavesResolvedAndItsTimeWithAnEvent()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4), SampleFindings.Make(8, 4));

                TriageOutcome outcome = await Triage(database, out _).MarkResolvedAsync(7, CancellationToken.None);

                Finding resolved = Read(database, 7);
                Finding other = Read(database, 8);
                FindingEvent added = Events(database).Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(resolved.Status, Is.EqualTo(FindingStatus.Resolved));
                    Assert.That(resolved.ResolvedUtc, Is.EqualTo(Now));
                    Assert.That(database.Scalar("SELECT Status FROM Findings WHERE Id = 7"), Is.EqualTo("Resolved"));

                    Assert.That(other.Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(other.ResolvedUtc, Is.Null);

                    Assert.That(added.FindingId, Is.EqualTo(7));
                    Assert.That(added.EventType, Is.EqualTo(FindingEventType.Resolved));
                    Assert.That(added.Actor, Is.EqualTo(FakeTriageActor.TesterName));
                    Assert.That(added.Detail, Is.Null);
                    Assert.That(added.ScanRunId, Is.Null);
                    Assert.That(added.OccurredUtc, Is.EqualTo(Now));
                }
            }
        }

        // The suppression columns are left as they are (decision 42): an expired false positive, which is Open by decision 9
        // though still Suppressed in the database, and an Open finding the scanner reopened, whose columns are kept for
        // reference
        [TestCase(FindingStatus.Suppressed)]
        [TestCase(FindingStatus.Open)]
        public async Task MarkResolved_LeavesTheSuppressionColumns(FindingStatus status)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding expired = SampleFindings.Make(7, 4, status: status);
                expired.SuppressedUntilUtc = new DateTime(2026, 10, 10, 0, 0, 0, DateTimeKind.Utc);
                expired.SuppressedBy = "alice";
                expired.SuppressionReason = "Waiting for the fix to ship";
                SampleFindings.Insert(database, expired);

                TriageOutcome outcome = await Triage(database, out _).MarkResolvedAsync(7, CancellationToken.None);

                Finding resolved = Read(database, 7);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(resolved.Status, Is.EqualTo(FindingStatus.Resolved));
                    Assert.That(resolved.SuppressedUntilUtc, Is.EqualTo(expired.SuppressedUntilUtc));
                    Assert.That(resolved.SuppressedBy, Is.EqualTo("alice"));
                    Assert.That(resolved.SuppressionReason, Is.EqualTo("Waiting for the fix to ship"));
                }
            }
        }

        // The page showed it Open, but by the time of the save it is a false positive, one with a date still to come, or
        // resolved already: the update matches no row, so nothing is saved, no event is added, and the changed line is logged
        // (decisions 4, 41 and 46)
        [TestCase(FindingStatus.Suppressed, null)]
        [TestCase(FindingStatus.Suppressed, "2026-11-12")]
        [TestCase(FindingStatus.Resolved, null)]
        public async Task MarkResolved_WhenNotOpen_IsChanged(FindingStatus status, string? until)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding changed = Changed(status, until);
                SampleFindings.Insert(database, changed);

                TriageOutcome outcome = await Triage(database, out FakeLogger<FindingTriage> logger).MarkResolvedAsync(7, CancellationToken.None);

                Finding unchanged = Read(database, 7);
                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Changed));
                    Assert.That(unchanged.Status, Is.EqualTo(status));
                    Assert.That(unchanged.ResolvedUtc, Is.EqualTo(changed.ResolvedUtc));
                    Assert.That(Events(database), Is.Empty);
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Information));
                    Assert.That(line.Message, Is.EqualTo("Finding 7 changed before the change by tester was saved; nothing was saved"));
                }
            }
        }

        // A finding is never deleted, so one that is not there is a page out of date like any other change (decision 41)
        [Test]
        public async Task MarkResolved_OfAFindingThatIsNotThere_IsChangedAndSavesNothing()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));

                TriageOutcome outcome = await Triage(database, out _).MarkResolvedAsync(9999, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Changed));
                    Assert.That(Read(database, 7).Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(Events(database), Is.Empty);
                }
            }
        }

        // Reopen
        // -------------------------------------------------------------------------------------------------------------

        // A false positive reopens to Open with its reason, date and name kept for reference, as the scanner leaves them when a
        // false positive expires (decision 43; RepoScanner's reconciliation rule 6). The other finding is not touched.
        [Test]
        public async Task Reopen_FromSuppressed_KeepsTheSuppressionColumns()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding suppressed = SampleFindings.Make(7, 4, status: FindingStatus.Suppressed);
                suppressed.SuppressedUntilUtc = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc);
                suppressed.SuppressedBy = "alice";
                suppressed.SuppressionReason = "Waiting for the fix to ship";
                Finding other = SampleFindings.Make(8, 4, status: FindingStatus.Suppressed);
                other.SuppressedBy = "bob";
                other.SuppressionReason = "Test fixture";
                SampleFindings.Insert(database, suppressed, other);

                TriageOutcome outcome = await Triage(database, out _).ReopenAsync(7, FindingState.Suppressed, CancellationToken.None);

                Finding reopened = Read(database, 7);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(reopened.Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(database.Scalar("SELECT Status FROM Findings WHERE Id = 7"), Is.EqualTo("Open"));
                    Assert.That(reopened.ResolvedUtc, Is.Null);
                    Assert.That(reopened.SuppressedUntilUtc, Is.EqualTo(suppressed.SuppressedUntilUtc));
                    Assert.That(reopened.SuppressedBy, Is.EqualTo("alice"));
                    Assert.That(reopened.SuppressionReason, Is.EqualTo("Waiting for the fix to ship"));
                    Assert.That(FindingStates.Of(reopened.Status, reopened.SuppressedUntilUtc, Now), Is.EqualTo(FindingState.Open));
                    Assert.That(Read(database, 8).Status, Is.EqualTo(FindingStatus.Suppressed));
                }
            }
        }

        // A resolved finding reopens to Open with its resolved time emptied: it is not resolved any more (decision 43). A
        // false positive's columns it may still hold are kept.
        [Test]
        public async Task Reopen_FromResolved_EmptiesResolvedUtc()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding resolved = SampleFindings.Make(7, 4, status: FindingStatus.Resolved);
                resolved.ResolvedUtc = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc);
                resolved.SuppressedBy = "alice";
                resolved.SuppressionReason = "Waiting for the fix to ship";
                SampleFindings.Insert(database, resolved);

                TriageOutcome outcome = await Triage(database, out _).ReopenAsync(7, FindingState.Resolved, CancellationToken.None);

                Finding reopened = Read(database, 7);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(reopened.Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(reopened.ResolvedUtc, Is.Null);
                    Assert.That(reopened.SuppressedBy, Is.EqualTo("alice"));
                    Assert.That(reopened.SuppressionReason, Is.EqualTo("Waiting for the fix to ship"));
                }
            }
        }

        // The event that makes it the finding's history: Reopened, by the tester, with no detail, at the clock's now, and no scan
        // run, since no scan caused it. An event of its own, so the first one is not erased (decisions 43 and 47).
        [TestCase(FindingState.Suppressed)]
        [TestCase(FindingState.Resolved)]
        public async Task Reopen_AddsAReopenedEventNamingTheActor(FindingState shownState)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, InState(shownState));

                await Triage(database, out _).ReopenAsync(7, shownState, CancellationToken.None);

                FindingEvent added = Events(database).Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(added.FindingId, Is.EqualTo(7));
                    Assert.That(added.EventType, Is.EqualTo(FindingEventType.Reopened));
                    Assert.That(added.Actor, Is.EqualTo(FakeTriageActor.TesterName));
                    Assert.That(added.Detail, Is.Null);
                    Assert.That(added.ScanRunId, Is.Null);
                    Assert.That(added.OccurredUtc, Is.EqualTo(Now));
                }
            }
        }

        // The page showed Suppressed or Resolved, but the finding is in another state by the time of the save, among them an
        // expired false positive, which is Open by decision 9: the update matches no row, so nothing is saved, no event is
        // added, and the changed line is logged (decisions 4, 41 and 46)
        [TestCase(FindingState.Suppressed, FindingStatus.Open, null)]
        [TestCase(FindingState.Suppressed, FindingStatus.Resolved, null)]
        [TestCase(FindingState.Suppressed, FindingStatus.Suppressed, "2026-10-14")]
        [TestCase(FindingState.Resolved, FindingStatus.Open, null)]
        [TestCase(FindingState.Resolved, FindingStatus.Suppressed, null)]
        [TestCase(FindingState.Resolved, FindingStatus.Suppressed, "2026-11-12")]
        public async Task Reopen_WhenNotInTheShownState_IsChanged(FindingState shownState, FindingStatus status, string? until)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding changed = Changed(status, until);
                SampleFindings.Insert(database, changed);

                TriageOutcome outcome = await Triage(database, out FakeLogger<FindingTriage> logger).ReopenAsync(7, shownState, CancellationToken.None);

                Finding unchanged = Read(database, 7);
                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Changed));
                    Assert.That(unchanged.Status, Is.EqualTo(status));
                    Assert.That(unchanged.ResolvedUtc, Is.EqualTo(changed.ResolvedUtc));
                    Assert.That(Events(database), Is.Empty);
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Information));
                    Assert.That(line.Message, Is.EqualTo("Finding 7 changed before the change by tester was saved; nothing was saved"));
                }
            }
        }

        [TestCase(FindingState.Suppressed)]
        [TestCase(FindingState.Resolved)]
        public async Task Reopen_OfAFindingThatIsNotThere_IsChangedAndSavesNothing(FindingState shownState)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, InState(shownState));

                TriageOutcome outcome = await Triage(database, out _).ReopenAsync(9999, shownState, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Changed));
                    Assert.That(Read(database, 7).Status, Is.Not.EqualTo(FindingStatus.Open));
                    Assert.That(Events(database), Is.Empty);
                }
            }
        }

        // An Open finding has nothing to reopen, and a state the dashboard does not know is no state to reopen from: the
        // service refuses both before it so much as makes a context, with nothing read, saved or logged
        [TestCase(FindingState.Open)]
        [TestCase((FindingState)99)]
        public void Reopen_FromOpen_Throws(FindingState shownState)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, SampleFindings.Make(7, 4));
                CountingFactory factory = new CountingFactory(database.Options);
                FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                FindingTriage triage = new FindingTriage(factory, new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(async () => await triage.ReopenAsync(7, shownState, CancellationToken.None), Throws.TypeOf<ArgumentException>());
                    Assert.That(factory.Created, Is.Zero);
                    Assert.That(logger.Collector.GetSnapshot(), Is.Empty);
                    Assert.That(Read(database, 7).Status, Is.EqualTo(FindingStatus.Open));
                    Assert.That(Events(database), Is.Empty);
                }
            }
        }

        // All three actions
        // -------------------------------------------------------------------------------------------------------------

        // One Information line for each saved change, naming the finding and who made it (decision 46)
        [TestCase(MarkFalsePositive, "Finding 7 marked false positive by tester")]
        [TestCase(MarkResolved, "Finding 7 marked resolved by tester")]
        [TestCase(ReopenFromSuppressed, "Finding 7 reopened by tester")]
        [TestCase(ReopenFromResolved, "Finding 7 reopened by tester")]
        public async Task EachAction_LogsItsLine(string action, string message)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, InStateFor(action));

                TriageOutcome outcome = await Run(Triage(database, out FakeLogger<FindingTriage> logger), action, CancellationToken.None);

                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Information));
                    Assert.That(line.Message, Is.EqualTo(message));
                    Assert.That(line.GetStructuredStateValue("FindingId"), Is.EqualTo("7"));
                    Assert.That(line.GetStructuredStateValue("Actor"), Is.EqualTo(FakeTriageActor.TesterName));
                    Assert.That(line.Exception, Is.Null);
                }
            }
        }

        // A database that cannot be opened: each action fails the same way, with one Error line naming the finding and the
        // exception, and the page is told Failed rather than given the exception (decision 46)
        [TestCase(MarkResolved)]
        [TestCase(ReopenFromSuppressed)]
        [TestCase(ReopenFromResolved)]
        public async Task EachAction_WhenTheDatabaseFails_LogsOnceAndIsFailed(string action)
        {
            string notADatabase = Path.GetTempFileName();
            File.WriteAllText(notADatabase, "This file is not a SQLite database, so opening it as one fails.");
            try
            {
                DbContextOptions<DashboardDbContext> unreadable = new DbContextOptionsBuilder<DashboardDbContext>()
                    .UseSqlite($"Data Source={notADatabase};Pooling=False")
                    .Options;
                FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                FindingTriage triage = new FindingTriage(new TestDbContextFactory(unreadable), new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);

                TriageOutcome outcome = await Run(triage, action, CancellationToken.None);

                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Failed));
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Error));
                    Assert.That(line.Message, Is.EqualTo("Could not save a change to finding 7"));
                    Assert.That(line.Exception, Is.InstanceOf<DbException>());
                }
            }
            finally
            {
                File.Delete(notADatabase);
            }
        }

        // The finding is updated, then its event cannot be saved: the transaction takes the update back, so a finding is never
        // resolved or reopened without the event that says who did it (decisions 42 and 43)
        [TestCase(MarkResolved)]
        [TestCase(ReopenFromSuppressed)]
        [TestCase(ReopenFromResolved)]
        public async Task EachAction_WhenTheEventCannotBeSaved_SavesNothing(string action)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding before = InStateFor(action);
                SampleFindings.Insert(database, before);
                DbContextOptions<DashboardDbContext> failingInsert = new DbContextOptionsBuilder<DashboardDbContext>(database.Options)
                    .AddInterceptors(new FailingEventInsert())
                    .Options;
                FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                FindingTriage triage = new FindingTriage(new TestDbContextFactory(failingInsert), new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);

                TriageOutcome outcome = await Run(triage, action, CancellationToken.None);

                Finding unchanged = Read(database, 7);
                FakeLogRecord line = TheOnlyRecord(logger);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Failed));
                    Assert.That(unchanged.Status, Is.EqualTo(before.Status));
                    Assert.That(unchanged.ResolvedUtc, Is.EqualTo(before.ResolvedUtc));
                    Assert.That(Events(database), Is.Empty);
                    Assert.That(line.Level, Is.EqualTo(LogLevel.Error));
                    Assert.That(line.Message, Is.EqualTo("Could not save a change to finding 7"));
                }
            }
        }

        // The page went away: the caller's own cancellation goes through with the caller's token, unlogged, and nothing is
        // saved (decision 46)
        [TestCase(MarkResolved)]
        [TestCase(ReopenFromSuppressed)]
        [TestCase(ReopenFromResolved)]
        public void EachAction_Cancelled_ThrowsAndLogsNothing(string action)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Finding before = InStateFor(action);
                SampleFindings.Insert(database, before);
                FindingTriage triage = Triage(database, out FakeLogger<FindingTriage> logger);

                using (CancellationTokenSource leaving = new CancellationTokenSource())
                {
                    leaving.Cancel();

                    OperationCanceledException? cancelled = Assert.CatchAsync<OperationCanceledException>(() => Run(triage, action, leaving.Token));

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(cancelled?.CancellationToken, Is.EqualTo(leaving.Token));
                        Assert.That(logger.Collector.GetSnapshot(), Is.Empty);
                        Assert.That(Read(database, 7).Status, Is.EqualTo(before.Status));
                        Assert.That(Events(database), Is.Empty);
                    }
                }
            }
        }

        // Microsoft.Data.SqlClient can report a command the caller cancelled as a SqlException rather than a cancellation: the
        // caller went away, so each action lets it through as the caller's own cancellation, unlogged (decision 46; Issue 3
        // plan, Review Focus 5)
        [TestCase(MarkResolved)]
        [TestCase(ReopenFromSuppressed)]
        public void EachAction_CancelledAndReportedAsAnotherError_ThrowsAndLogsNothing(string action)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                using (CancellationTokenSource leaving = new CancellationTokenSource())
                {
                    Finding before = InStateFor(action);
                    SampleFindings.Insert(database, before);
                    DbContextOptions<DashboardDbContext> cancelledUpdate = new DbContextOptionsBuilder<DashboardDbContext>(database.Options)
                        .AddInterceptors(new CancelledUpdate(leaving))
                        .Options;
                    FakeLogger<FindingTriage> logger = new FakeLogger<FindingTriage>();
                    FindingTriage triage = new FindingTriage(new TestDbContextFactory(cancelledUpdate), new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);

                    OperationCanceledException? cancelled = Assert.CatchAsync<OperationCanceledException>(() => Run(triage, action, leaving.Token));

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(cancelled?.CancellationToken, Is.EqualTo(leaving.Token));
                        Assert.That(cancelled?.InnerException, Is.InstanceOf<InvalidOperationException>());
                        Assert.That(logger.Collector.GetSnapshot(), Is.Empty);
                        Assert.That(Read(database, 7).Status, Is.EqualTo(before.Status));
                        Assert.That(Events(database), Is.Empty);
                    }
                }
            }
        }

        // The service as the app makes it, over the test's database, with a clock at Now and the tester's name
        private static FindingTriage Triage(SqliteTestDatabase database, out FakeLogger<FindingTriage> logger)
        {
            logger = new FakeLogger<FindingTriage>();
            return new FindingTriage(database.CreateFactory(), new FakeTimeProvider(new DateTimeOffset(Now)), new FakeTriageActor(), logger);
        }

        // The four ways a test names an action, each with the state its finding starts in: Mark false positive and Mark
        // resolved act on an Open finding, Reopen on a Suppressed or a Resolved one
        private const string MarkFalsePositive = "MarkFalsePositive";
        private const string MarkResolved = "MarkResolved";
        private const string ReopenFromSuppressed = "ReopenFromSuppressed";
        private const string ReopenFromResolved = "ReopenFromResolved";

        // Finding 7 in the state this action acts on
        private static Finding InStateFor(string action)
        {
            return action switch
            {
                ReopenFromSuppressed => InState(FindingState.Suppressed),
                ReopenFromResolved => InState(FindingState.Resolved),
                _ => InState(FindingState.Open)
            };
        }

        // Finding 7 of repository 4 in this state: a false positive with no end date, with its reason and name, or one resolved
        // by the scanner at 02:00 on 14 Oct
        private static Finding InState(FindingState state)
        {
            switch (state)
            {
                case FindingState.Suppressed:
                    Finding suppressed = SampleFindings.Make(7, 4, status: FindingStatus.Suppressed);
                    suppressed.SuppressedBy = "alice";
                    suppressed.SuppressionReason = "Waiting for the fix to ship";
                    return suppressed;
                case FindingState.Resolved:
                    Finding resolved = SampleFindings.Make(7, 4, status: FindingStatus.Resolved);
                    resolved.ResolvedUtc = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc);
                    return resolved;
                default:
                    return SampleFindings.Make(7, 4);
            }
        }

        // Finding 7 as another change left it: this status, a false positive's reason and name when Suppressed, with the date it
        // ends or none, and the time it was resolved when Resolved
        private static Finding Changed(FindingStatus status, string? until)
        {
            Finding changed = SampleFindings.Make(7, 4, status: status);
            if (status == FindingStatus.Suppressed)
            {
                changed.SuppressedUntilUtc = until is null ? null : DateTime.SpecifyKind(DateTime.Parse(until, CultureInfo.InvariantCulture), DateTimeKind.Utc);
                changed.SuppressedBy = "alice";
                changed.SuppressionReason = "Waiting for the fix to ship";
            }
            else if (status == FindingStatus.Resolved)
            {
                changed.ResolvedUtc = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc);
            }

            return changed;
        }

        // The action a test names, on finding 7
        private static Task<TriageOutcome> Run(FindingTriage triage, string action, CancellationToken cancellationToken)
        {
            return action switch
            {
                MarkFalsePositive => triage.MarkFalsePositiveAsync(7, Reason, Until, cancellationToken),
                MarkResolved => triage.MarkResolvedAsync(7, cancellationToken),
                ReopenFromSuppressed => triage.ReopenAsync(7, FindingState.Suppressed, cancellationToken),
                _ => triage.ReopenAsync(7, FindingState.Resolved, cancellationToken)
            };
        }

        private static Finding Read(SqliteTestDatabase database, int id)
        {
            using (DashboardDbContext context = new DashboardDbContext(database.Options))
            {
                return context.Findings.AsNoTracking().Single(finding => finding.Id == id);
            }
        }

        private static IReadOnlyList<FindingEvent> Events(SqliteTestDatabase database)
        {
            using (DashboardDbContext context = new DashboardDbContext(database.Options))
            {
                return context.FindingEvents.AsNoTracking().OrderBy(added => added.Id).ToList();
            }
        }

        // Exactly one line was logged: each outcome is logged once
        private static FakeLogRecord TheOnlyRecord(FakeLogger<FindingTriage> logger)
        {
            IReadOnlyList<FakeLogRecord> records = logger.Collector.GetSnapshot();
            Assert.That(records, Has.Count.EqualTo(1));
            return records[0];
        }

        // The factory the service takes, counting the contexts it makes, so a test can see a refused reason reach no database
        private sealed class CountingFactory : IDbContextFactory<DashboardDbContext>
        {
            private readonly DbContextOptions<DashboardDbContext> _options;

            public CountingFactory(DbContextOptions<DashboardDbContext> options)
            {
                _options = options;
            }

            public int Created { get; private set; }

            public DashboardDbContext CreateDbContext()
            {
                Created++;
                return new DashboardDbContext(_options);
            }
        }

        // Fails the event's insert, after the finding's update has run in the same transaction
        private sealed class FailingEventInsert : DbCommandInterceptor
        {
            public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
            {
                if (command.CommandText.Contains("INSERT INTO \"FindingEvents\"", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The event could not be written.");
                }

                return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
            }
        }

        // Plays SqlClient cancelling the update: the caller's token is cancelled as the command runs, and the command fails
        // with an exception that is not a cancellation
        private sealed class CancelledUpdate : DbCommandInterceptor
        {
            private readonly CancellationTokenSource _caller;

            public CancelledUpdate(CancellationTokenSource caller)
            {
                _caller = caller;
            }

            public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                _caller.Cancel();
                throw new InvalidOperationException("Operation cancelled by user.");
            }
        }
    }
}
