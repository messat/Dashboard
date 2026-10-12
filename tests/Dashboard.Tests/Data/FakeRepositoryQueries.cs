using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Stands in for the repository queries: each call takes the next answer, and the last answer repeats, so a test can
    // make one read fail and the next succeed, or hold a read open until it says so
    internal sealed class FakeRepositoryQueries : IRepositoryQueries
    {
        private readonly Queue<Func<Task<int>>> _answers;

        public FakeRepositoryQueries(params Func<Task<int>>[] answers)
        {
            _answers = new Queue<Func<Task<int>>>(answers);
        }

        public int Calls { get; private set; }

        public async Task<int> CountAsync(CancellationToken cancellationToken)
        {
            Calls++;
            Func<Task<int>> answer = _answers.Count > 1 ? _answers.Dequeue() : _answers.Peek();
            return await answer();
        }
    }
}
