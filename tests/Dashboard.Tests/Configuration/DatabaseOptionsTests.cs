using Dashboard.Configuration;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Dashboard.Tests.Configuration
{
    // Dashboard:Database:ConnectionString must be a SQL Server connection string naming a server and a database, so a
    // typo is one line and exit 2 at start-up, not a failed page later (Issue 1 design, Settings). No failure ever
    // holds the value, which may hold a password in Azure.
    [TestFixture]
    public class DatabaseOptionsTests
    {
        private const string WindowsAuthentication = @"Server=.\SQLEXPRESS;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True";

        // The same validator that ValidateDataAnnotations() registers in Program
        private readonly DataAnnotationValidateOptions<DatabaseOptions> _validator = new DataAnnotationValidateOptions<DatabaseOptions>(null);

        [Test]
        public void Validate_WithAWindowsAuthenticationString_Passes()
        {
            ValidateOptionsResult result = _validator.Validate(null, new DatabaseOptions { ConnectionString = WindowsAuthentication });

            Assert.That(result.Succeeded, Is.True, result.FailureMessage);
        }

        [Test]
        public void Validate_WhenMissing_FailsNamingTheEnvironmentVariable()
        {
            ValidateOptionsResult result = _validator.Validate(null, new DatabaseOptions());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Failed, Is.True);
                Assert.That(result.FailureMessage, Does.Contain("Dashboard:Database:ConnectionString is required"));
                Assert.That(result.FailureMessage, Does.Contain("Dashboard__Database__ConnectionString"));
            }
        }

        [Test]
        public void Validate_WhenNotAConnectionString_Fails()
        {
            ValidateOptionsResult result = _validator.Validate(null, new DatabaseOptions { ConnectionString = "not a connection string" });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Failed, Is.True);
                Assert.That(result.FailureMessage, Does.Contain("Dashboard:Database:ConnectionString is not a SQL Server connection string."));
            }
        }

        // A word where SQL Server expects a number makes SqlConnectionStringBuilder throw FormatException, not
        // ArgumentException: still a wrong setting, one line and exit 2 (final review, Important 1)
        [TestCase(@"Server=.\SQLEXPRESS;Database=RepoScanner;Connect Timeout=abc")]
        [TestCase(@"Server=.\SQLEXPRESS;Database=RepoScanner;Command Timeout=30s")]
        [TestCase(@"Server=.\SQLEXPRESS;Database=RepoScanner;Max Pool Size=lots")]
        public void Validate_WithAWordWhereANumberGoes_Fails(string connectionString)
        {
            ValidateOptionsResult result = _validator.Validate(null, new DatabaseOptions { ConnectionString = connectionString });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Failed, Is.True);
                Assert.That(result.FailureMessage, Does.Contain("Dashboard:Database:ConnectionString is not a SQL Server connection string."));
            }
        }

        [Test]
        public void Validate_WithoutAServer_Fails()
        {
            ValidateOptionsResult result = _validator.Validate(null, new DatabaseOptions { ConnectionString = "Database=RepoScanner;Trusted_Connection=True" });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Failed, Is.True);
                Assert.That(result.FailureMessage, Does.Contain("Dashboard:Database:ConnectionString must name a server (Server=) and a database (Database=)."));
            }
        }

        [Test]
        public void Validate_WithoutADatabase_Fails()
        {
            ValidateOptionsResult result = _validator.Validate(null, new DatabaseOptions { ConnectionString = @"Server=.\SQLEXPRESS;Trusted_Connection=True" });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Failed, Is.True);
                Assert.That(result.FailureMessage, Does.Contain("must name a server (Server=) and a database (Database=)."));
            }
        }

        // Azure SQL with SQL authentication would carry a password (Issue 1 plan, Review Focus 2)
        [TestCase("Database=RepoScanner;Password=Secret-0001")]
        [TestCase("Password=Secret-0001;this part is not a keyword")]
        public void Validate_WhenInvalid_NeverNamesThePassword(string connectionString)
        {
            ValidateOptionsResult result = _validator.Validate(null, new DatabaseOptions { ConnectionString = connectionString });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Failed, Is.True);
                Assert.That(result.FailureMessage, Does.Not.Contain("Secret-0001"));
            }
        }

        // The connection string as Azure's portal writes it, with the synonyms Data Source and Initial Catalog and a
        // tcp: prefix (Issue 1 plan, Review Focus 3)
        [Test]
        public void ServerAndDatabaseName_WithAzureStyleKeywords_ReadBackExactly()
        {
            DatabaseOptions options = new DatabaseOptions
            {
                ConnectionString = "Data Source=tcp:lumina-sql.database.windows.net,1433;Initial Catalog=RepoScanner;Authentication=Active Directory Managed Identity"
            };

            ValidateOptionsResult result = _validator.Validate(null, options);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Succeeded, Is.True, result.FailureMessage);
                Assert.That(options.ServerName(), Is.EqualTo("tcp:lumina-sql.database.windows.net,1433"));
                Assert.That(options.DatabaseName(), Is.EqualTo("RepoScanner"));
            }
        }

        [Test]
        public void ServerAndDatabaseName_WithWindowsAuthentication_ReadBackExactly()
        {
            DatabaseOptions options = new DatabaseOptions { ConnectionString = WindowsAuthentication };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(options.ServerName(), Is.EqualTo(@".\SQLEXPRESS"));
                Assert.That(options.DatabaseName(), Is.EqualTo("RepoScanner"));
            }
        }
    }
}
