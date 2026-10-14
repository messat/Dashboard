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

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Repository>(MapRepository);
            modelBuilder.Entity<ScanRun>(MapScanRun);
            modelBuilder.Entity<Finding>(MapFinding);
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

        // Only the columns the Repositories page counts by (Issue 3 design, decision 24)
        private static void MapFinding(EntityTypeBuilder<Finding> builder)
        {
            builder.ToTable("Findings");
            builder.HasKey(finding => finding.Id);
            StoreAsText(builder.Property(finding => finding.Severity));
            StoreAsText(builder.Property(finding => finding.Status));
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
