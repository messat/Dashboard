using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dashboard.Data
{
    // The dashboard's own copy of the scan database's model (DASH-ADR-001): the tables and columns it reads, mapped as
    // RepoScanner's configurations map them. RepoScanner owns the schema and its migrations; this context has none, and
    // the app never calls Migrate or EnsureCreated. It holds no connection string: whoever creates it passes the options
    // in (SQL Server from Program, SQLite in the tests).
    public sealed class DashboardDbContext : DbContext
    {
        // RepoScanner's rule (ADR-019), as its FindingConfiguration writes it: a suppression must have a reason. Mapped so
        // the tests' SQLite database refuses a Suppressed row with none, as SQL Server does; the app never creates a table,
        // so only the tests' EnsureCreated uses it (Issue 5 design, decision 7). Square brackets quote a name on both.
        private const string SuppressionReasonRule = "[Status] <> 'Suppressed' OR [SuppressionReason] IS NOT NULL";

        public DashboardDbContext(DbContextOptions<DashboardDbContext> options)
            : base(options)
        {
        }

        public DbSet<Repository> Repositories
        {
            get
            {
                return Set<Repository>();
            }
        }

        public DbSet<ScanRun> ScanRuns
        {
            get
            {
                return Set<ScanRun>();
            }
        }

        public DbSet<Finding> Findings
        {
            get
            {
                return Set<Finding>();
            }
        }

        public DbSet<FindingEvent> FindingEvents
        {
            get
            {
                return Set<FindingEvent>();
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Repository>(MapRepository);
            modelBuilder.Entity<ScanRun>(MapScanRun);
            modelBuilder.Entity<Finding>(MapFinding);
            modelBuilder.Entity<FindingEvent>(MapFindingEvent);
        }

        private static void MapRepository(EntityTypeBuilder<Repository> builder)
        {
            builder.ToTable("Repositories");
            builder.HasKey(repository => repository.Id);
            builder.Property(repository => repository.ProjectName).IsRequired().HasMaxLength(256);
            builder.Property(repository => repository.Name).IsRequired().HasMaxLength(256);
            builder.Property(repository => repository.DefaultBranch).IsRequired().HasMaxLength(256);
        }

        private static void MapScanRun(EntityTypeBuilder<ScanRun> builder)
        {
            builder.ToTable("ScanRuns");
            builder.HasKey(scanRun => scanRun.Id);
            StoreAsText(builder.Property(scanRun => scanRun.Status));
        }

        // Each column as RepoScanner's FindingConfiguration maps it: length, Unicode and whether it is optional
        // (Issue 5 design, decision 5). Fingerprint and SecretHash are not mapped at all, and nor are its index and
        // foreign key: the dashboard filters and joins in its own queries and creates no table.
        private static void MapFinding(EntityTypeBuilder<Finding> builder)
        {
            builder.ToTable("Findings", table => table.HasCheckConstraint("CK_Findings_SuppressionReason", SuppressionReasonRule));
            builder.HasKey(finding => finding.Id);

            StoreAsText(builder.Property(finding => finding.ScannerType));

            // Rule IDs are only ever ASCII
            builder.Property(finding => finding.RuleId).IsRequired().HasMaxLength(10).IsUnicode(false);
            StoreAsText(builder.Property(finding => finding.Severity));
            builder.Property(finding => finding.FilePath).IsRequired().HasMaxLength(1024);
            builder.Property(finding => finding.Message).IsRequired().HasMaxLength(1000);

            // Secret findings only; the raw secret value is never stored
            builder.Property(finding => finding.MaskedPreview).HasMaxLength(200);

            // Package findings only
            builder.Property(finding => finding.PackageName).HasMaxLength(256);
            builder.Property(finding => finding.PackageVersion).HasMaxLength(64);
            builder.Property(finding => finding.AdvisoryUrl).HasMaxLength(2048);

            StoreAsText(builder.Property(finding => finding.Status));
            builder.Property(finding => finding.SuppressedBy).HasMaxLength(256);
            builder.Property(finding => finding.SuppressionReason).HasMaxLength(1000);
        }

        // As RepoScanner's FindingEventConfiguration maps it, without its two foreign keys or its index (Issue 5 design,
        // decision 6)
        private static void MapFindingEvent(EntityTypeBuilder<FindingEvent> builder)
        {
            builder.ToTable("FindingEvents");
            builder.HasKey(findingEvent => findingEvent.Id);
            StoreAsText(builder.Property(findingEvent => findingEvent.EventType));
            builder.Property(findingEvent => findingEvent.Actor).IsRequired().HasMaxLength(256);
            builder.Property(findingEvent => findingEvent.Detail).HasMaxLength(1000);
        }

        // An enum stored as its name, as RepoScanner's IsStoredAsText stores it: varchar(20), never a number
        private static void StoreAsText<TEnum>(PropertyBuilder<TEnum> property)
        {
            property.HasConversion<string>()
                .HasMaxLength(20)
                .IsUnicode(false)
                .IsRequired();
        }
    }
}
