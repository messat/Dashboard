using System;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Stands in for the database's migration history: answers with a fixed migration ID, none, or a failure. Static
    // factories rather than two constructors, so Returning(null) is never ambiguous.
    internal sealed class FakeMigrationHistory : IMigrationHistory
    {
        private readonly string? _newest;
        private readonly Exception? _exception;

        private FakeMigrationHistory(string? newest, Exception? exception)
        {
            _newest = newest;
            _exception = exception;
        }

        public static FakeMigrationHistory Returning(string? newest)
        {
            return new FakeMigrationHistory(newest, exception: null);
        }

        public static FakeMigrationHistory Throwing(Exception exception)
        {
            return new FakeMigrationHistory(newest: null, exception);
        }

        public Task<string?> GetNewestMigrationAsync(CancellationToken cancellationToken)
        {
            if (_exception is not null)
            {
                return Task.FromException<string?>(_exception);
            }

            return Task.FromResult(_newest);
        }
    }
}
