using System;
using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Components.Shared
{
    // What keeps a page live, which Repositories and Scan activity each had a copy of: the read made now (the first read, a
    // filter change, a page change), the re-read every interval while the page is connected, a tick skipped while a read
    // runs, reads numbered so an older answer never replaces a newer one, one log line when an outage starts and one when
    // it ends, and every read cancelled when the page closes. A helper the page creates and owns, not a base class, so
    // pages stay ComponentBase and this is tested without rendering one. The page keeps its own log lines, through the two
    // log callbacks, and its own persisting (Issue 4a design, decisions 1 to 5).
    //
    // The page calls ReadAsync on its dispatcher, and Start's invokeAsync runs each re-read there too, so the reads are
    // numbered one at a time. Nothing here awaits with ConfigureAwait(false): apply and the after action touch the page,
    // which only its dispatcher may.
    public sealed class LiveReader<T> : IDisposable
    {
        private readonly Func<CancellationToken, Task<T>> _read;
        private readonly Func<T, Task> _apply;
        private readonly Action<Exception> _logFailing;
        private readonly Action _logReadingAgain;

        private readonly CancellationTokenSource _stopping = new CancellationTokenSource();

        // Taken once, while the source is live: asking a disposed source for its token throws, and a page's send that ends
        // after the page closed still asks the token whether to show anything (decision 6)
        private readonly CancellationToken _stoppingToken;

        private PeriodicTimer? _timer;

        // Each read, first, re-read or for a change, takes the next number. An answer from a read older than the newest
        // started is dropped, so the rows of a filter no longer chosen never replace the newer filter's (Issue 4 plan,
        // Review Focus 3; decision 5).
        private int _readsStarted;

        // True from the start of the newest read to its end, so a tick that comes meanwhile is skipped, not queued. Set on
        // the page's dispatcher and read by the timer's loop.
        private volatile bool _reading;

        private bool _failed;

        // Read by tests on their own thread while the timer's loop counts on another (decision 7)
        private int _ticksHandled;

        private bool _disposed;

        // The read, given the Stopping token; what to do with the newest answer; and the page's two log lines, one for the
        // first failure of an outage and one for reading again (decision 3)
        public LiveReader(Func<CancellationToken, Task<T>> read, Func<T, Task> apply, Action<Exception> logFailing, Action logReadingAgain)
        {
            _read = read;
            _apply = apply;
            _logFailing = logFailing;
            _logReadingAgain = logReadingAgain;
            _stoppingToken = _stopping.Token;
        }

        // Whether the last read the page heard from failed, kept until a read succeeds: the page shows its error bar and
        // persists it while true
        public bool Failed
        {
            get
            {
                return _failed;
            }
        }

        public bool Reading
        {
            get
            {
                return _reading;
            }
        }

        // Cancelled when the page closes. Each read is given it, and the page gives it to anything else it starts that
        // should stop with it, such as Repositories' Scan now sends (decisions 5 and 6).
        public CancellationToken Stopping
        {
            get
            {
                return _stoppingToken;
            }
        }

        // The ticks the timer has handled, each read or skipped, for tests: a count this owns is the only sign that a
        // skipped tick happened, so a test can assert once the ticks are known to have run (decision 7)
        internal int TicksHandled
        {
            get
            {
                return Volatile.Read(ref _ticksHandled);
            }
        }

        // What the page restored from prerendering, which read for it. A failure passed over was logged there, so a failing
        // read here logs nothing more and a good one logs reading again, once (decision 4).
        public void Restore(bool failed)
        {
            _failed = failed;
        }

        // Reads now. Never throws: a failure is logged and shown through Failed. One Error line when reading starts failing
        // and one Information line when it reads again, not one every 10 seconds (Issue 3 design, decision 25; Issue 4
        // design, decision 19).
        public async Task ReadAsync()
        {
            int read = ++_readsStarted;
            _reading = true;
            try
            {
                T answer = await _read(_stoppingToken);

                // Overtaken by a newer read, for a filter or a page chosen since: this is the answer for one no longer
                // chosen (Issue 4 plan, Review Focus 3)
                if (read != _readsStarted)
                {
                    return;
                }

                if (_failed)
                {
                    _logReadingAgain();
                }

                _failed = false;

                // Inside the try, as Scan activity's SetPageAsync was: an answer the page cannot take counts as a failed
                // read (Issue 4a plan, Review Focus 5)
                await _apply(answer);
            }
            catch (Exception) when (_stoppingToken.IsCancellationRequested)
            {
                // The page was closed while it read: nothing to show and nothing wrong. Any exception, not only a
                // cancellation, since Microsoft.Data.SqlClient can report a command cancelled this way as a SqlException.
            }
            catch (Exception) when (read != _readsStarted)
            {
                // A read already overtaken failed: the newer read says whether the database can be read
            }
            catch (Exception exception)
            {
                if (!_failed)
                {
                    _logFailing(exception);
                }

                _failed = true;
            }
            finally
            {
                // Only the newest read ends the reading: an older one ending says nothing of the newer one still running
                if (read == _readsStarted)
                {
                    _reading = false;
                }
            }
        }

        // Called from the page's first interactive render, never prerendering, so the timer runs only while the page is
        // connected, whether or not the first read succeeded. invokeAsync is the page's InvokeAsync, so each re-read runs
        // on its dispatcher, and afterReRead runs after each, good or failed, normally to draw the page (decision 3).
        public void Start(TimeProvider clock, TimeSpan interval, Func<Func<Task>, Task> invokeAsync, Action afterReRead)
        {
            _timer = new PeriodicTimer(interval, clock);
            // Not awaited: it runs until the page is disposed, and catches its own failures
            _ = ReReadEveryIntervalAsync(_timer, invokeAsync, afterReRead);
        }

        private async Task ReReadEveryIntervalAsync(PeriodicTimer timer, Func<Func<Task>, Task> invokeAsync, Action afterReRead)
        {
            try
            {
                while (await timer.WaitForNextTickAsync(_stoppingToken))
                {
                    // A tick while a read is still running is skipped, not queued (decision 5): the read is started, not
                    // awaited, so the timer's next tick finds it still running rather than waiting behind it
                    if (!_reading)
                    {
                        _reading = true;
                        _ = invokeAsync(() => ReReadAsync(afterReRead));
                    }

                    // Once the tick's read has started or been skipped, so a test that has waited for the count knows which
                    // (decision 7)
                    Interlocked.Increment(ref _ticksHandled);
                }
            }
            catch (OperationCanceledException)
            {
                // The page was closed
            }
        }

        // The read is over before the page draws what it found, so a tick due once the new rows are on screen is never
        // skipped for a read already done. A page closed meanwhile is not drawn (Issue 4a plan, Review Focus 4).
        private async Task ReReadAsync(Action afterReRead)
        {
            await ReadAsync();

            if (!_stoppingToken.IsCancellationRequested)
            {
                afterReRead();
            }
        }

        // The timer stops with the page, and a read still running is cancelled and shows nothing. Once only: cancelling a
        // disposed source throws.
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stopping.Cancel();
            _timer?.Dispose();
            _stopping.Dispose();
        }
    }
}
