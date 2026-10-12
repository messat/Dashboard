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

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Repository>(MapRepository);
            modelBuilder.Entity<ScanRun>(MapScanRun);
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

            // Stored as its name, as RepoScanner stores it: varchar(20), never a number
            builder.Property(scanRun => scanRun.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsUnicode(false)
                .IsRequired();
        }
    }
}
