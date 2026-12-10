using System;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    [TestFixture]
    public class RepositoryQueriesTests
    {
        [Test]
        public async Task CountAsync_ReturnsTheNumberOfRepositories()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                RepositoryQueries queries = new RepositoryQueries(database.CreateFactory());

                int whenEmpty = await queries.CountAsync(CancellationToken.None);
                AddRepositories(database, 3);
                int afterThree = await queries.CountAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(whenEmpty, Is.Zero);
                    Assert.That(afterThree, Is.EqualTo(3));
                }
            }
        }

        private static void AddRepositories(SqliteTestDatabase database, int count)
        {
            using (DashboardDbContext context = new DashboardDbContext(database.Options))
            {
                for (int number = 1; number <= count; number++)
                {
                    context.Repositories.Add(new Repository { AzureDevOpsId = Guid.NewGuid(), ProjectName = "Kudos Wall", Name = $"repo-{number}", DefaultBranch = "main" });
                }

                context.SaveChanges();
            }
        }
    }
}
