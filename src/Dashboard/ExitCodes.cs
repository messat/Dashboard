namespace Dashboard
{
    // Process exit codes, as the scanner's and the enqueuer's. The dashboard only exits when it cannot start, or when
    // it is stopped; on App Service a non-zero exit is restarted and shows in the log stream.
    public static class ExitCodes
    {
        // Served until it was stopped
        public const int Success = 0;

        // The scan database could not be reached or its schema did not match (from #96), or something else went wrong
        public const int Failure = 1;

        // Settings are missing or invalid, so the dashboard did not start
        public const int InvalidConfiguration = 2;
    }
}
