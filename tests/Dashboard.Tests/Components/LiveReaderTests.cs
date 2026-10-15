using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Components.Shared;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The re-read the Repositories and Scan activity pages share, on its own with a fake clock and a read the test controls:
    // only the newest answer is applied, an outage is logged once and its end once, a read the page cancelled by closing
    // logs nothing, a tick during a slow read is skipped, and nothing runs after Dispose (Issue 4a design, decisions 2 to 7)
    [TestFixture]
    public class LiveReaderTests
    {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

        // The pages' 10 seconds, though any interval would do
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

        // How long a wait on the timer's thread may take before the test fails: a condition with a limit, never a fixed
        // sleep (Issue 4a plan, Global Constraints)
        private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

        [Test]
        public async Task ReadAsync_AppliesTheAnswer()
        {
            FakeRead read = new FakeRead(Answer(1));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                await reader.ReadAsync();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 1 }));
                    Assert.That(read.Calls, Is.EqualTo(1));
                    // The read is given the token cancelled when the page closes (decision 5)
                    Assert.That(read.LastToken, Is.EqualTo(reader.Stopping));
                    Assert.That(reader.Failed, Is.False);
                    Assert.That(reader.Reading, Is.False);
                    Assert.That(recorded.Failing, Is.Empty);
                    Assert.That(recorded.ReadingAgain, Is.Zero);
                }
            }
        }

        // A newer read, for a filter chosen since, answers first; the older read's answer, for a filter no longer chosen,
        // comes after it and is dropped (decision 5; Issue 4 plan, Review Focus 3)
        [Test]
        public async Task ReadAsync_WhenOvertaken_DropsTheOlderAnswer()
        {
            TaskCompletionSource<int> first = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource<int> second = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeRead read = new FakeRead(Held(first), Held(second));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                Task firstRead = reader.ReadAsync();
                Task secondRead = reader.ReadAsync();
                bool readingBeforeTheSecondEnds = reader.Reading;

                second.SetResult(2);
                await secondRead;
                bool readingAfterTheSecondEnds = reader.Reading;
                first.SetResult(1);
                await firstRead;

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 2 }));
                    Assert.That(readingBeforeTheSecondEnds, Is.True);
                    Assert.That(readingAfterTheSecondEnds, Is.False);
                    Assert.That(reader.Reading, Is.False);
                    Assert.That(reader.Failed, Is.False);
                    Assert.That(recorded.Failing, Is.Empty);
                }
            }
        }

        // An older read that fails while a newer one runs says nothing of the database, and its end says nothing of the
        // newer read still running: no log line, not Failed, still Reading (decision 5; Issue 4 plan, Review Focus 3)
        [Test]
        public async Task ReadAsync_WhenAnOvertakenReadFails_LogsNothing()
        {
            TaskCompletionSource<int> first = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource<int> second = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeRead read = new FakeRead(Held(first), Held(second));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                Task firstRead = reader.ReadAsync();
                Task secondRead = reader.ReadAsync();

                first.SetException(new InvalidOperationException("The database went away"));
                await firstRead;
                bool failedAfterTheFirst = reader.Failed;
                bool readingAfterTheFirst = reader.Reading;
                second.SetResult(2);
                await secondRead;

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(recorded.Failing, Is.Empty);
                    Assert.That(recorded.ReadingAgain, Is.Zero);
                    Assert.That(failedAfterTheFirst, Is.False);
                    Assert.That(readingAfterTheFirst, Is.True, "An older read ending ended the newer read's Reading");
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 2 }));
                    Assert.That(reader.Reading, Is.False);
                    Assert.That(reader.Failed, Is.False);
                }
            }
        }

        // One outage is one Error line, not one every 10 seconds, with the exception that started it (Issue 3 design,
        // decision 25; Issue 4 design, decision 19)
        [Test]
        public async Task ReadAsync_FailingThreeTimes_LogsOnceAndIsFailed()
        {
            InvalidOperationException firstFailure = new InvalidOperationException("The database went away");
            FakeRead read = new FakeRead(Fails(firstFailure), Fails(new InvalidOperationException("Still away")));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                await reader.ReadAsync();
                await reader.ReadAsync();
                await reader.ReadAsync();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(read.Calls, Is.EqualTo(3));
                    Assert.That(recorded.Failing, Is.EqualTo(new[] { firstFailure }));
                    Assert.That(recorded.ReadingAgain, Is.Zero);
                    Assert.That(reader.Failed, Is.True);
                    Assert.That(reader.Reading, Is.False);
                    Assert.That(recorded.Applied, Is.Empty);
                }
            }
        }

        // The end of an outage is one Information line, however many good reads follow (Issue 3 design, decision 25)
        [Test]
        public async Task ReadAsync_AfterFailing_LogsReadingAgainOnceAndIsNotFailed()
        {
            FakeRead read = new FakeRead(Fails(new InvalidOperationException("The database went away")), Answer(5), Answer(6));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                await reader.ReadAsync();
                await reader.ReadAsync();
                await reader.ReadAsync();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(recorded.Failing, Has.Count.EqualTo(1));
                    Assert.That(recorded.ReadingAgain, Is.EqualTo(1));
                    Assert.That(reader.Failed, Is.False);
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 5, 6 }));
                }
            }
        }

        // An answer the page cannot take counts as a failed read, as when Scan activity's SetPageAsync ran inside the read's
        // try: logged once, and Failed (Issue 4a plan, Review Focus 5)
        [Test]
        public async Task ReadAsync_WhenApplyingThrows_CountsAsAFailedRead()
        {
            InvalidOperationException applying = new InvalidOperationException("The paginator could not take the count");
            FakeRead read = new FakeRead(Answer(1));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = new LiveReader<int>(read.ReadAsync, answer => Task.FromException(applying), recorded.LogFailing, recorded.LogReadingAgain))
            {
                await reader.ReadAsync();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(recorded.Failing, Is.EqualTo(new[] { applying }));
                    Assert.That(recorded.ReadingAgain, Is.Zero);
                    Assert.That(reader.Failed, Is.True);
                    Assert.That(reader.Reading, Is.False);
                }
            }
        }

        // Microsoft.Data.SqlClient can report a command the page cancelled as an exception other than a cancellation: the
        // page went away, so the read is not a failed one, nothing is logged and nothing is thrown (decision 5; Issue 3
        // plan, Review Focus 5)
        [Test]
        public async Task ReadAsync_CancelledByDispose_LogsNothingEvenWhenItThrows()
        {
            FakeRead read = new FakeRead(ThrowsWhenCancelled());
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                Task reading = reader.ReadAsync();
                reader.Dispose();
                // Throws here if the read's exception escaped
                await reading;

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(read.LastToken.IsCancellationRequested, Is.True, "The read was not cancelled when the page closed");
                    Assert.That(recorded.Failing, Is.Empty);
                    Assert.That(recorded.ReadingAgain, Is.Zero);
                    Assert.That(reader.Failed, Is.False);
                    Assert.That(recorded.Applied, Is.Empty);
                }
            }
        }

        // A failure passed over from prerendering was logged there, so its end is logged here, once (decision 4)
        [Test]
        public async Task Restore_Failed_ThenAGoodRead_LogsReadingAgainOnce()
        {
            FakeRead read = new FakeRead(Answer(1), Answer(2));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                reader.Restore(true);
                bool failedWhenRestored = reader.Failed;
                await reader.ReadAsync();
                await reader.ReadAsync();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(failedWhenRestored, Is.True);
                    Assert.That(recorded.ReadingAgain, Is.EqualTo(1));
                    Assert.That(recorded.Failing, Is.Empty);
                    Assert.That(reader.Failed, Is.False);
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 1, 2 }));
                }
            }
        }

        // An outage passed over from prerendering that is still going on was logged there, so a failing read here logs
        // nothing and the page stays Failed (decision 4; Issue 4a plan, Review Focus 3)
        [Test]
        public async Task Restore_Failed_ThenAFailingRead_LogsNothing()
        {
            FakeRead read = new FakeRead(Fails(new InvalidOperationException("Still away")));
            Recorded recorded = new Recorded();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                reader.Restore(true);
                await reader.ReadAsync();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(read.Calls, Is.EqualTo(1));
                    Assert.That(recorded.Failing, Is.Empty);
                    Assert.That(recorded.ReadingAgain, Is.Zero);
                    Assert.That(reader.Failed, Is.True);
                    Assert.That(recorded.Applied, Is.Empty);
                }
            }
        }

        // Each interval reads again and then runs the after action, once the read is over: a page draws what it read only
        // then, so a tick due once the new rows are on screen is never skipped for a read already done (decision 3)
        [Test]
        public async Task Start_EachInterval_ReadsAgainAndRunsTheAfterAction()
        {
            FakeRead read = new FakeRead(Answer(1), Answer(2), Answer(3));
            Recorded recorded = new Recorded();
            FakeTimeProvider clock = new FakeTimeProvider(Now);
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                await reader.ReadAsync();
                ConcurrentQueue<bool> readingWhenAfter = new ConcurrentQueue<bool>();
                reader.Start(clock, Interval, work => work(), () =>
                {
                    readingWhenAfter.Enqueue(reader.Reading);
                    recorded.AfterReRead();
                });

                clock.Advance(Interval);
                WaitUntil(() => recorded.AfterReReads == 1, "the first re-read's after action");
                clock.Advance(Interval);
                WaitUntil(() => recorded.AfterReReads == 2, "the second re-read's after action");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(read.Calls, Is.EqualTo(3));
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 1, 2, 3 }));
                    Assert.That(readingWhenAfter, Is.EqualTo(new[] { false, false }), "The after action ran while its read was still Reading");
                }
            }
        }

        // A failed re-read still runs the after action, so the page draws its error bar (decision 3)
        [Test]
        public async Task Start_AReReadThatFails_StillRunsTheAfterAction()
        {
            InvalidOperationException outage = new InvalidOperationException("The database went away");
            FakeRead read = new FakeRead(Answer(1), Fails(outage));
            Recorded recorded = new Recorded();
            FakeTimeProvider clock = new FakeTimeProvider(Now);
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                await reader.ReadAsync();
                reader.Start(clock, Interval, work => work(), recorded.AfterReRead);

                clock.Advance(Interval);
                WaitUntil(() => recorded.AfterReReads == 1, "the failed re-read's after action");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(read.Calls, Is.EqualTo(2));
                    Assert.That(reader.Failed, Is.True);
                    Assert.That(recorded.Failing, Is.EqualTo(new[] { outage }));
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 1 }));
                }
            }
        }

        // A tick that comes while a read is still running is skipped, not queued. Asserted once the ticks are known to have
        // run, by the count of ticks handled, so it holds every run, and fails every run when the skip is removed
        // (decision 7; criterion 4)
        [Test]
        public async Task Start_TicksDuringASlowRead_AreSkipped()
        {
            TaskCompletionSource<int> slow = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeRead read = new FakeRead(Answer(1), Held(slow), Answer(3));
            Recorded recorded = new Recorded();
            FakeTimeProvider clock = new FakeTimeProvider(Now);
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                await reader.ReadAsync();
                reader.Start(clock, Interval, work => work(), recorded.AfterReRead);

                // Tick 1 starts the slow read, and ticks 2 and 3 come while it runs. Each tick is waited for before the
                // next: the timer drops a tick that comes before its loop has taken the last.
                clock.Advance(Interval);
                WaitUntil(() => reader.TicksHandled == 1, "tick 1");
                clock.Advance(Interval);
                WaitUntil(() => reader.TicksHandled == 2, "tick 2");
                clock.Advance(Interval);
                WaitUntil(() => reader.TicksHandled == 3, "tick 3");
                int callsDuringTheSlowRead = read.Calls;

                slow.SetResult(2);
                // The slow read ends its Reading in a continuation of its own, which may not have run yet: a tick before it
                // would be skipped too (Ruling 1)
                WaitUntil(() => !reader.Reading, "the slow read to end");
                clock.Advance(Interval);
                WaitUntil(() => reader.TicksHandled == 4, "tick 4");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(callsDuringTheSlowRead, Is.EqualTo(2), "The ticks during the slow read were queued");
                    Assert.That(read.Calls, Is.EqualTo(3));
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 1, 2, 3 }));
                }
            }
        }

        // Leaving the page: the timer stops, nothing is read or run after, and the token stays readable, since a page's send
        // that ends after it closed asks it whether to show anything (decisions 5 and 6)
        [Test]
        public async Task Dispose_StopsTheTimer()
        {
            FakeRead read = new FakeRead(Answer(1));
            Recorded recorded = new Recorded();
            FakeTimeProvider clock = new FakeTimeProvider(Now);
            LiveReader<int> reader = Reader(read, recorded);
            await reader.ReadAsync();
            reader.Start(clock, Interval, work => work(), recorded.AfterReRead);

            reader.Dispose();
            clock.Advance(Interval * 3);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read.Calls, Is.EqualTo(1));
                Assert.That(recorded.AfterReReads, Is.Zero);
                Assert.That(reader.TicksHandled, Is.Zero);
                Assert.That(reader.Stopping.IsCancellationRequested, Is.True);
                // Dispose may be called again, as IDisposable allows
                Assert.That(() => reader.Dispose(), Throws.Nothing);
            }
        }

        // The page closed while a re-read runs: the read is cancelled, nothing is logged though it throws, and the after
        // action never runs on a disposed page (Issue 4a plan, Review Focus 4)
        [Test]
        public async Task Dispose_WhileAReReadRuns_RunsNothingAfter()
        {
            FakeRead read = new FakeRead(Answer(1), ThrowsWhenCancelled());
            Recorded recorded = new Recorded();
            FakeTimeProvider clock = new FakeTimeProvider(Now);
            ConcurrentQueue<Task> reReads = new ConcurrentQueue<Task>();
            using (LiveReader<int> reader = Reader(read, recorded))
            {
                await reader.ReadAsync();
                // As the page's InvokeAsync, keeping each re-read so the test can wait for it to end
                reader.Start(clock, Interval, work =>
                {
                    Task reRead = work();
                    reReads.Enqueue(reRead);
                    return reRead;
                }, recorded.AfterReRead);

                clock.Advance(Interval);
                WaitUntil(() => reader.TicksHandled == 1, "the re-read to start");
                reader.Dispose();
                await reReads.Single();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(read.Calls, Is.EqualTo(2));
                    Assert.That(read.LastToken.IsCancellationRequested, Is.True, "The re-read was not cancelled when the page closed");
                    Assert.That(recorded.AfterReReads, Is.Zero, "The after action ran on a closed page");
                    Assert.That(recorded.Failing, Is.Empty);
                    Assert.That(recorded.ReadingAgain, Is.Zero);
                    Assert.That(reader.Failed, Is.False);
                    Assert.That(recorded.Applied, Is.EqualTo(new[] { 1 }));
                }
            }
        }

        // The reader as a page makes it, with the test's read and the callbacks recorded
        private static LiveReader<int> Reader(FakeRead read, Recorded recorded)
        {
            return new LiveReader<int>(read.ReadAsync, recorded.Apply, recorded.LogFailing, recorded.LogReadingAgain);
        }

        // Waits for work on the timer's thread with a condition and a limit, never a fixed sleep
        private static void WaitUntil(Func<bool> condition, string what)
        {
            Assert.That(SpinWait.SpinUntil(condition, WaitLimit), Is.True, "Timed out waiting for " + what);
        }

        private static Func<CancellationToken, Task<int>> Answer(int answer)
        {
            return cancellationToken => Task.FromResult(answer);
        }

        private static Func<CancellationToken, Task<int>> Fails(Exception exception)
        {
            return cancellationToken => Task.FromException<int>(exception);
        }

        // A read that answers when the test completes its source
        private static Func<CancellationToken, Task<int>> Held(TaskCompletionSource<int> hold)
        {
            return cancellationToken => hold.Task;
        }

        // A read that runs until its token is cancelled and then throws, not a cancellation but an
        // InvalidOperationException, as Microsoft.Data.SqlClient can for a command cancelled
        private static Func<CancellationToken, Task<int>> ThrowsWhenCancelled()
        {
            return cancellationToken =>
            {
                TaskCompletionSource<int> read = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                cancellationToken.Register(() => read.SetException(new InvalidOperationException("Operation cancelled by user.")));
                return read.Task;
            };
        }

        // The read the reader is given. Each call takes the next step, and every call after the last takes the last; the
        // calls are counted and the last token kept, for the test to read from its own thread.
        private sealed class FakeRead
        {
            private readonly Func<CancellationToken, Task<int>>[] _steps;
            private int _calls;

            public FakeRead(params Func<CancellationToken, Task<int>>[] steps)
            {
                _steps = steps;
            }

            public int Calls
            {
                get
                {
                    return Volatile.Read(ref _calls);
                }
            }

            public CancellationToken LastToken { get; private set; }

            public Task<int> ReadAsync(CancellationToken cancellationToken)
            {
                // The token first, so a test that has waited for the count sees it
                LastToken = cancellationToken;
                int call = Interlocked.Increment(ref _calls);
                return _steps[Math.Min(call, _steps.Length) - 1](cancellationToken);
            }
        }

        // What the reader did with the page's callbacks, recorded from whichever thread it ran on
        private sealed class Recorded
        {
            private readonly ConcurrentQueue<int> _applied = new ConcurrentQueue<int>();
            private readonly ConcurrentQueue<Exception> _failing = new ConcurrentQueue<Exception>();
            private int _readingAgain;
            private int _afterReReads;

            public IReadOnlyList<int> Applied
            {
                get
                {
                    return _applied.ToArray();
                }
            }

            public IReadOnlyList<Exception> Failing
            {
                get
                {
                    return _failing.ToArray();
                }
            }

            public int ReadingAgain
            {
                get
                {
                    return Volatile.Read(ref _readingAgain);
                }
            }

            public int AfterReReads
            {
                get
                {
                    return Volatile.Read(ref _afterReReads);
                }
            }

            public Task Apply(int answer)
            {
                _applied.Enqueue(answer);
                return Task.CompletedTask;
            }

            public void LogFailing(Exception exception)
            {
                _failing.Enqueue(exception);
            }

            public void LogReadingAgain()
            {
                Interlocked.Increment(ref _readingAgain);
            }

            public void AfterReRead()
            {
                Interlocked.Increment(ref _afterReReads);
            }
        }
    }
}
