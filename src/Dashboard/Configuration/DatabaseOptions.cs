using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.Data.SqlClient;

namespace Dashboard.Configuration
{
    // The scan database the dashboard reads, bound from the "Dashboard:Database" section and validated when the app
    // starts (Issue 1 design, Settings). Locally a user environment variable holds the connection string, never a
    // committed file (RepoScanner ADR-007). No failure message holds the value, which may hold a password in Azure.
    public sealed record DatabaseOptions : IValidatableObject
    {
        public const string SectionName = "Dashboard:Database";

        [Required(ErrorMessage = "Dashboard:Database:ConnectionString is required: set the user environment variable Dashboard__Database__ConnectionString (README: Run locally).")]
        public string ConnectionString { get; init; } = string.Empty;

        // Runs after the attribute check above passes, so the connection string is never empty here
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            SqlConnectionStringBuilder? builder = TryParse(ConnectionString);
            if (builder is null)
            {
                yield return new ValidationResult(
                    "Dashboard:Database:ConnectionString is not a SQL Server connection string.",
                    new[] { nameof(ConnectionString) });
                yield break;
            }

            if (string.IsNullOrWhiteSpace(builder.DataSource) || string.IsNullOrWhiteSpace(builder.InitialCatalog))
            {
                yield return new ValidationResult(
                    "Dashboard:Database:ConnectionString must name a server (Server=) and a database (Database=).",
                    new[] { nameof(ConnectionString) });
            }
        }

        // The server, as the start-up lines name it, rather than the whole connection string (Issue 1 design, decision 12)
        public string ServerName()
        {
            return new SqlConnectionStringBuilder(ConnectionString).DataSource;
        }

        public string DatabaseName()
        {
            return new SqlConnectionStringBuilder(ConnectionString).InitialCatalog;
        }

        // SQL Server's own reading of a connection string, which makes no network call. It accepts the synonyms Azure's
        // portal writes, such as Data Source and Initial Catalog. It throws ArgumentException for a string it cannot
        // split into keywords, and FormatException for a word where a number goes, such as Connect Timeout=30s.
        private static SqlConnectionStringBuilder? TryParse(string connectionString)
        {
            try
            {
                return new SqlConnectionStringBuilder(connectionString);
            }
            catch (Exception exception) when (exception is ArgumentException or FormatException)
            {
                return null;
            }
        }
    }
}
