using System;

namespace Dashboard.Data
{
    // The scan database is not at the migration the dashboard was written for, or has none. The message says what to do;
    // Program logs it as one line and exits 1 (Issue 1 design, decision 12).
    public sealed class ScanDatabaseSchemaException : Exception
    {
        public ScanDatabaseSchemaException(string problem)
            : base(problem)
        {
        }
    }
}
