using System;
using System.Collections.Generic;
using System.Linq;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // The local database's six Repositories rows as they were on 2026-10-14, so the data, page and contract tests work
    // with the names and ids the end-to-end check (#91) meets. Ids 1 and 6 are the two victim-repo rows in Kudos Wall that
    // only their Azure DevOps IDs tell apart (Issue 3 design, decision 14).
    internal static class SampleRepositories
    {
        public static IReadOnlyList<Repository> Rows { get; } = new[]
        {
            Row(1, "victim-repo", "a94e21f6-edd0-4fa7-be1e-100495de6249", "main"),
            Row(2, "Power Platform ALM", "0bbcb27b-b2b1-47eb-9553-1aa8d23de74e", "develop"),
            Row(3, "Kudos-Wall", "7404a173-665e-4ed1-847b-2bc04757ec6d", "develop"),
            Row(4, "ProblemApp", "a10aaa4b-2a48-403e-81dd-8724f07b3f85", "main"),
            Row(5, "DynamicsWorkbench", "571382eb-bcf9-4905-a249-d3d382215550", "develop"),
            Row(6, "victim-repo", "36c582af-93e3-1074-ddb1-59e2d924a496", "main")
        };

        // One summary per row, each with the given latest scan and open counts, in the order ListAsync gives them: by
        // name, then project, then Azure DevOps ID (decision 13)
        public static IReadOnlyList<RepositorySummary> Summaries(LatestScan? latestScan = null, int openCritical = 0, int openHigh = 0, int openMedium = 0, int openLow = 0)
        {
            return Rows
                .Select(row => Summary(row, latestScan, openCritical, openHigh, openMedium, openLow))
                .OrderBy(summary => summary.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(summary => summary.ProjectName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(summary => summary.AzureDevOpsId)
                .ToList();
        }

        public static RepositorySummary Summary(Repository row, LatestScan? latestScan = null, int openCritical = 0, int openHigh = 0, int openMedium = 0, int openLow = 0)
        {
            return new RepositorySummary(row.Id, row.AzureDevOpsId, row.ProjectName, row.Name, row.DefaultBranch, latestScan, openCritical, openHigh, openMedium, openLow);
        }

        // The row with this id, as a test names it
        public static Repository WithId(int id)
        {
            return Rows.Single(row => row.Id == id);
        }

        private static Repository Row(int id, string name, string azureDevOpsId, string defaultBranch)
        {
            return new Repository { Id = id, AzureDevOpsId = Guid.Parse(azureDevOpsId), ProjectName = "Kudos Wall", Name = name, DefaultBranch = defaultBranch };
        }
    }
}
