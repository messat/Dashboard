using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Stands in for the Home page's read, as FakeRepositoryListQueries does for Repositories: each call takes the next
    // answer and the last one repeats, so a test can make one read fail and the next succeed, or hold a read open until it
    // says so, and keeps the token it was given
    internal sealed class FakeHomeQueries : IHomeQueries
    {
        private readonly Queue<Func<Task<HomeOverview>>> _answers;

        public FakeHomeQueries(params Func<Task<HomeOverview>>[] answers)
        {
            _answers = new Queue<Func<Task<HomeOverview>>>(answers);
        }

        public int ReadCalls { get; private set; }

        // The token the last read was given, so a test can see the page cancel a read it closed during
        public CancellationToken LastToken { get; private set; }

        // Every read answers with this overview
        public static FakeHomeQueries Returning(HomeOverview overview)
        {
            return new FakeHomeQueries(() => Task.FromResult(overview));
        }

        public async Task<HomeOverview> ReadAsync(CancellationToken cancellationToken)
        {
            ReadCalls++;
            LastToken = cancellationToken;
            Func<Task<HomeOverview>> answer = _answers.Count > 1 ? _answers.Dequeue() : _answers.Peek();
            return await answer();
        }
    }
}
