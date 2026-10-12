using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // The scan database's record of the migrations RepoScanner has applied to it
    public interface IMigrationHistory
    {
        // The newest migration's ID, or null when none is applied or the history table does not exist. Throws
        // ScanDatabaseUnavailableException when the database cannot be read.
        Task<string?> GetNewestMigrationAsync(CancellationToken cancellationToken);
    }
}
