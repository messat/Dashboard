using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Stands in for the Findings page's queries, as FakeScanRunQueries stands in for Scan activity's. ListAsync answers as
    // it does: each call takes the next answer and the last one repeats, so a test can make one read fail and the next
    // succeed, or hold a read open until it says so; it keeps what it was last asked for. ListRepositoriesAsync answers
    // Repositories, or throws RepositoriesFailure when a test sets one. GetAsync answers the same way from its own queue,
    // each answer given the id asked for, so a test can answer one finding and hold another.
    internal sealed class FakeFindingQueries : IFindingQueries
    {
        private readonly Queue<Func<Task<FindingPage>>> _answers;
        private readonly Queue<Func<int, Task<FindingDetail?>>> _detailAnswers = new Queue<Func<int, Task<FindingDetail?>>>();
        private readonly List<int> _getIds = new List<int>();

        public FakeFindingQueries(params Func<Task<FindingPage>>[] answers)
        {
            _answers = new Queue<Func<Task<FindingPage>>>(answers);
        }

        public int ListCalls { get; private set; }

        public int GetCalls { get; private set; }

        // Every id GetAsync was asked for, in order, so a test can see which finding each read was for
        public IReadOnlyList<int> GetIds
        {
            get
            {
                return _getIds;
            }
        }

        // What the last list call asked for, so a test can see the filter and the page the page read
        public FindingFilter? LastFilter { get; private set; }

        public int LastSkip { get; private set; }

        public int LastTake { get; private set; }

        // The token the last list call was given, so a test can see the page cancel a read it closed during
        public CancellationToken LastToken { get; private set; }

        // The token the last get call was given, so a test can see a finding's page cancel a read it closed during
        public CancellationToken LastGetToken { get; private set; }

        // The repositories the select lists: the six sample rows unless a test sets others
        public IReadOnlyList<RepositoryOption> Repositories { get; set; } = SampleScanRuns.Options();

        // Thrown by ListRepositoriesAsync instead of answering, as a database that fails would
        public Exception? RepositoriesFailure { get; set; }

        // Every list call answers with this page
        public static FakeFindingQueries Returning(FindingPage page)
        {
            return new FakeFindingQueries(() => Task.FromResult(page));
        }

        // Every get call answers with this finding, or with null for none, whatever id it is asked for
        public static FakeFindingQueries ReturningDetail(FindingDetail? detail)
        {
            return new FakeFindingQueries().WithDetail(detail);
        }

        public FakeFindingQueries WithDetail(FindingDetail? detail)
        {
            return WithDetails(_ => Task.FromResult(detail));
        }

        // Each get call takes the next answer and the last one repeats, as ListAsync does
        public FakeFindingQueries WithDetails(params Func<int, Task<FindingDetail?>>[] answers)
        {
            _detailAnswers.Clear();
            foreach (Func<int, Task<FindingDetail?>> answer in answers)
            {
                _detailAnswers.Enqueue(answer);
            }

            return this;
        }

        // Each get call answers with the finding that has the id it is asked for, or null for an id none of these has
        public FakeFindingQueries WithDetailsById(params FindingDetail[] details)
        {
            return WithDetails(id => Task.FromResult<FindingDetail?>(details.SingleOrDefault(detail => detail.Id == id)));
        }

        public async Task<FindingPage> ListAsync(FindingFilter filter, int skip, int take, CancellationToken cancellationToken)
        {
            ListCalls++;
            LastFilter = filter;
            LastSkip = skip;
            LastTake = take;
            LastToken = cancellationToken;
            Func<Task<FindingPage>> answer = _answers.Count > 1 ? _answers.Dequeue() : _answers.Peek();
            return await answer();
        }

        public async Task<FindingDetail?> GetAsync(int id, CancellationToken cancellationToken)
        {
            GetCalls++;
            _getIds.Add(id);
            LastGetToken = cancellationToken;
            Func<int, Task<FindingDetail?>> answer = _detailAnswers.Count > 1 ? _detailAnswers.Dequeue() : _detailAnswers.Peek();
            return await answer(id);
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
