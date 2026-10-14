using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Stands in for the Repositories page's queries. ListAsync answers as FakeRepositoryQueries does: each call takes the
    // next answer and the last one repeats, so a test can make one read fail and the next succeed, or hold a read open
    // until it says so, and keeps the token it was given. GetAsync answers from Repositories, or throws GetFailure when a test sets one.
    internal sealed class FakeRepositoryListQueries : IRepositoryListQueries
    {
        private readonly Queue<Func<Task<IReadOnlyList<RepositorySummary>>>> _answers;

        public FakeRepositoryListQueries(params Func<Task<IReadOnlyList<RepositorySummary>>>[] answers)
        {
            _answers = new Queue<Func<Task<IReadOnlyList<RepositorySummary>>>>(answers);
        }

        public int ListCalls { get; private set; }

        // The token the last list call was given, so a test can see the page cancel a read it closed during
        public CancellationToken LastListToken { get; private set; }

        // The rows GetAsync reads by Id; an Id not here reads as a row that is gone
        public Dictionary<int, Repository> Repositories { get; set; } = new Dictionary<int, Repository>();

        // Thrown by GetAsync instead of answering, as a database that fails would
        public Exception? GetFailure { get; set; }

        // Every list call answers with these rows
        public static FakeRepositoryListQueries Returning(IReadOnlyList<RepositorySummary> rows)
        {
            return new FakeRepositoryListQueries(() => Task.FromResult(rows));
        }

        public async Task<IReadOnlyList<RepositorySummary>> ListAsync(CancellationToken cancellationToken)
        {
            ListCalls++;
            LastListToken = cancellationToken;
            Func<Task<IReadOnlyList<RepositorySummary>>> answer = _answers.Count > 1 ? _answers.Dequeue() : _answers.Peek();
            return await answer();
        }

        public Task<Repository?> GetAsync(int id, CancellationToken cancellationToken)
        {
            if (GetFailure is not null)
            {
                return Task.FromException<Repository?>(GetFailure);
            }

            return Task.FromResult(Repositories.TryGetValue(id, out Repository? repository) ? repository : null);
        }
    }
}
