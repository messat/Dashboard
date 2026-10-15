using System;
using System.Collections.Generic;
using System.Linq;
using Dashboard.Components.Shared;
using Dashboard.Tests.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The same-name rule Repositories and Scan activity share: a repository whose name and project another repository
    // has too shows the start of its Azure DevOps ID under the name (Issue 4 design, decision 4; Issue 3 design, decision 14)
    [TestFixture]
    public class RepositoryLabelTests
    {
        [Test]
        public void Twins_OfTheSampleRows_AreTheTwoVictimRepos()
        {
            // The local database's rows: ids 1 and 6 are the two victim-repo rows in Kudos Wall
            IEnumerable<(int Id, string Name, string ProjectName)> rows = SampleRepositories.Rows.Select(row => (row.Id, row.Name, row.ProjectName));

            Assert.That(RepositoryLabel.Twins(rows), Is.EquivalentTo(new[] { 1, 6 }));
        }

        [Test]
        public void Twins_IgnoresCase()
        {
            (int Id, string Name, string ProjectName)[] rows = { (1, "Victim-Repo", "kudos wall"), (2, "victim-repo", "Kudos Wall") };

            Assert.That(RepositoryLabel.Twins(rows), Is.EquivalentTo(new[] { 1, 2 }));
        }

        [Test]
        public void Twins_SameNameOtherProject_AreNot()
        {
            (int Id, string Name, string ProjectName)[] rows = { (1, "victim-repo", "Kudos Wall"), (2, "victim-repo", "Other Project") };

            Assert.That(RepositoryLabel.Twins(rows), Is.Empty);
        }

        [Test]
        public void ProjectLine_ForATwin_AddsTheIdsStart()
        {
            string line = RepositoryLabel.ProjectLine("Kudos Wall", Guid.Parse("36c582af-93e3-1074-ddb1-59e2d924a496"), isTwin: true);

            Assert.That(line, Is.EqualTo("Kudos Wall · 36c582af"));
        }

        [Test]
        public void ProjectLine_OtherwiseIsTheProject()
        {
            string line = RepositoryLabel.ProjectLine("Kudos Wall", Guid.Parse("36c582af-93e3-1074-ddb1-59e2d924a496"), isTwin: false);

            Assert.That(line, Is.EqualTo("Kudos Wall"));
        }
    }
}
