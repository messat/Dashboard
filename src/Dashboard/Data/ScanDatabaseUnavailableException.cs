using System;

namespace Dashboard.Data
{
    // The scan database could not be reached or read at start-up. The message names the server and database and the
    // first line of the provider's error, never the connection string; Program logs it as one line and exits 1.
    public sealed class ScanDatabaseUnavailableException : Exception
    {
        public ScanDatabaseUnavailableException(string problem, Exception innerException)
            : base(problem, innerException)
        {
        }
    }
}
