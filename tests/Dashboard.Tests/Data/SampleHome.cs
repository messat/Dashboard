using System;
using System.Collections.Generic;
using System.Linq;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Home's read as the local database gave it on 2026-10-16, so the figures tests meet the numbers the checks by hand
    // meet: 6 repositories and 57 open findings, 5 Critical, 21 High, 24 Medium and 7 Low, 28 secrets, 19 packages and 10
    // code patterns. Every newest run is Completed: the nightly ones on 12 Oct at 11:50, and an on-demand one for
    // victim-repo a94e21f6 (Id 1) on 15 Oct at 22:37. Times are of Unspecified kind, as SQL Server gives them back (Issue 6
    // design, Testing).
    internal static class SampleHome
    {
        // Noon on the day the design was written: the newest run is 13 h old and nothing is 7 days old
        public static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

        public static readonly DateTime Nightly = new DateTime(2026, 10, 12, 11, 50, 0, DateTimeKind.Unspecified);

        public static readonly DateTime OnDemand = new DateTime(2026, 10, 15, 22, 37, 0, DateTimeKind.Unspecified);

        public static HomeOverview Local()
        {
            return Of(28, 19, 10,
                Repository(1, new LatestScan(1005, ScanRunStatus.Completed, OnDemand), 2, 8, 3, 1),
                Repository(2, new LatestScan(997, ScanRunStatus.Completed, Nightly)),
                Repository(3, new LatestScan(998, ScanRunStatus.Completed, Nightly), 0, 0, 12, 2),
                Repository(4, new LatestScan(999, ScanRunStatus.Completed, Nightly), 1, 3, 4, 1),
                Repository(5, new LatestScan(1000, ScanRunStatus.Completed, Nightly), 0, 2, 2, 2),
                Repository(6, new LatestScan(1001, ScanRunStatus.Completed, Nightly), 2, 8, 3, 1));
        }

        // The sample repository with this Id, its newest run and its open findings per severity
        public static RepositorySummary Repository(int id, LatestScan? latestScan, int critical = 0, int high = 0, int medium = 0, int low = 0)
        {
            return SampleRepositories.Summary(SampleRepositories.WithId(id), latestScan, critical, high, medium, low);
        }

        // An overview of these repositories in Repositories' order, as the read gives them, with these open findings per type
        public static HomeOverview Of(int secrets, int packages, int codePatterns, params RepositorySummary[] repositories)
        {
            IReadOnlyList<RepositorySummary> ordered = repositories
                .OrderBy(summary => summary.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(summary => summary.ProjectName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(summary => summary.AzureDevOpsId)
                .ToList();
            return new HomeOverview(ordered, secrets, packages, codePatterns);
        }
    }
}
