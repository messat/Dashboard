using System.ComponentModel.DataAnnotations;

namespace Dashboard.Configuration
{
    // How the console writes log lines (Issue 1 design, decision 17; RepoScanner ADR-028): read from the
    // Dashboard:Logging section and checked when the app starts, like every settings group, so a wrong value is one
    // line and exit 2. As the enqueuer's LoggingOptions, with Dashboard: for Enqueuer:.
    public sealed record LoggingOptions
    {
        public const string SectionName = "Dashboard:Logging";

        // Text or Json, in any case. Not set: text in Development, JSON everywhere else (ConsoleLogFormat).
        [RegularExpression("^(?i:text|json)$", ErrorMessage = "Dashboard:Logging:Format must be Text or Json")]
        public string? Format { get; init; }
    }
}
