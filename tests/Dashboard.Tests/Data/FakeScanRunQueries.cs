using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Stands in for the Scan activity page's queries. ListAsync answers as FakeRepositoryListQueries does: each call takes
    // the next answer and the last one repeats, so a test can make one read fail and the next succeed, or hold a read open
    // until it says so; it keeps what it was last asked for. ListRepositoriesAsync answers Repositories, or throws
    // RepositoriesFailure when a test sets one.
    internal sealed class FakeScanRunQueries : IScanRunQueries
    {
        private readonly Queue<Func<Task<ScanRunPage>>> _answers;

        public FakeScanRunQueries(params Func<Task<ScanRunPage>>[] answers)
        {
            _answers = new Queue<Func<Task<ScanRunPage>>>(answers);
        }

        public int ListCalls { get; private set; }

        // What the last list call asked for, so a test can see the filter and the page the page read
        public ScanRunFilter? LastFilter { get; private set; }

        public int LastSkip { get; private set; }

        public int LastTake { get; private set; }

        // The token the last list call was given, so a test can see the page cancel a read it closed during
        public CancellationToken LastToken { get; private set; }

        // The repositories the select lists: the six sample rows unless a test sets others
        public IReadOnlyList<RepositoryOption> Repositories { get; set; } = SampleScanRuns.Options();

        // Thrown by ListRepositoriesAsync instead of answering, as a database that fails would
        public Exception? RepositoriesFailure { get; set; }

        // Every list call answers with this page
        public static FakeScanRunQueries Returning(ScanRunPage page)
        {
            return new FakeScanRunQueries(() => Task.FromResult(page));
        }

        public async Task<ScanRunPage> ListAsync(ScanRunFilter filter, int skip, int take, CancellationToken cancellationToken)
        {
            ListCalls++;
            LastFilter = filter;
            LastSkip = skip;
            LastTake = take;
            LastToken = cancellationToken;
            Func<Task<ScanRunPage>> answer = _answers.Count > 1 ? _answers.Dequeue() : _answers.Peek();
            return await answer();
        }

        public Task<IReadOnlyList<RepositoryOption>> ListRepositoriesAsync(CancellationToken cancellationToken)
        {
            if (RepositoriesFailure is not null)
            {
                return Task.FromException<IReadOnlyList<RepositoryOption>>(RepositoriesFailure);
            }

            return Task.FromResult(Repositories);
        }
    }
}
