using System;
using Dashboard.Data;
using Dashboard.Queue;
using NUnit.Framework;

namespace Dashboard.Tests.Queue
{
    // The request is built from a Repositories row (Issue 3 design, decision 16)
    [TestFixture]
    public class ScanRequestTests
    {
        [Test]
        public void For_ARepositoryRow_CopiesItsFieldsAndTheCorrelationId()
        {
            Guid azureDevOpsId = new Guid("a94e21f6-edd0-4fa7-be1e-100495de6249");
            Guid correlationId = new Guid("5b1c6f3e-8a2d-4e7f-9c1a-2d3e4f5a6b7c");
            Repository row = new Repository { Id = 1, AzureDevOpsId = azureDevOpsId, ProjectName = "Kudos Wall", Name = "victim-repo", DefaultBranch = "main" };

            ScanRequest request = ScanRequest.For(row, correlationId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(request.CorrelationId, Is.EqualTo(correlationId));
                Assert.That(request.RepositoryId, Is.EqualTo(azureDevOpsId));
                Assert.That(request.ProjectName, Is.EqualTo("Kudos Wall"));
                Assert.That(request.RepositoryName, Is.EqualTo("victim-repo"));
                Assert.That(request.DefaultBranch, Is.EqualTo("main"));
            }
        }
    }
}
