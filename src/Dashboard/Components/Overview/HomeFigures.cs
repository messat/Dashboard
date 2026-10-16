using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dashboard.Components.Shared;
using Dashboard.Data;

namespace Dashboard.Components.Overview
{
    // One of Home's five cards: its label, its value with the UTC time in a tooltip when the value is a time, the severity
    // badge beside the value or the run's status badge in its line, the line under it, and where the whole card goes
    // (Issue 6 design, decisions 7 and 8)
    public sealed record StatCard(string Label, string Value, string? ValueTooltip, Severity? Severity, ScanRunStatus? ScanStatus, string Line, string Href);

    // The bar chart: the legend's four totals and a row per repository (Issue 6 design, decisions 11 to 15)
    public sealed record BarChart(IReadOnlyList<SeverityTotal> Legend, IReadOnlyList<BarRow> Rows);

    // One legend badge: a severity and its open findings across every repository, kept at 0
    public sealed record SeverityTotal(Severity Severity, int Count);

    // One repository's row: its name and project line, its total, its segments, and the link on its label
    public sealed record BarRow(int RepositoryId, Guid AzureDevOpsId, string Name, string ProjectLine, int Total, IReadOnlyList<BarSegment> Segments, string Href);

    // One segment: its severity and count, its width as a percentage of the row, its name for screen readers and its link
    public sealed record BarSegment(Severity Severity, int Count, double Percent, string Label, string Href);

    // The donut: the total open, which is the Open findings card's number, and a slice per type (Issue 6 design, decisions
    // 17 to 23)
    public sealed record Donut(int Total, IReadOnlyList<DonutSlice> Slices);

    // One type's slice and legend row: its count and whole-number share, its arc's length and its distance from 12 o'clock
    // round the ring, in SVG units, and its link. A type at 0 has no arc but keeps its legend row.
    public sealed record DonutSlice(ScannerType Type, string Label, int Count, int Percent, double Length, double Offset, string Href);

    // Why a repository is in the Needs attention list, in the order the list runs (Issue 6 design, decisions 24 and 25)
    public enum AttentionReason
    {
        Failed,
        Stale,
        Critical
    }

    // One Needs attention line: why, which repository, the words, the UTC time behind them for a tooltip when there is one,
    // and where the line goes (Issue 6 design, decision 25)
    public sealed record AttentionLine(AttentionReason Reason, int RepositoryId, string Name, string ProjectLine, string Text, DateTime? TimeUtc, string Href);

    // Everything Home draws, worked out from one read and "now" without rendering anything, so the rules, which are mostly
    // arithmetic and wording, are tested as data; the components only draw what this gives them (Issue 6 design, decision 33)
    public static class HomeFigures
    {
        // A repository whose newest run started this many days ago or more is stale (decision 24)
        public const int StaleDays = 7;

        // The donut's ring: a circle of radius 70 with an 18 px stroke, 2 px between slices, and no slice shorter than 4 px
        // (decision 18)
        public const double DonutRadius = 70;
        public const double DonutStroke = 18;
        public const double DonutGap = 2;
        public const double DonutMinLength = 4;
        public static readonly double DonutCircumference = 2 * Math.PI * DonutRadius;

        // The donut's slices in ChartSpec.dc.html's order, with the legend's words (decisions 18 and 20)
        private static readonly IReadOnlyList<(ScannerType Type, string Label)> Types = new[]
        {
            (ScannerType.Secret, "Secrets"),
            (ScannerType.Package, "Packages"),
            (ScannerType.CodePattern, "Code patterns")
        };

        // The bar chart's and the legend's order, worst first (decisions 11 and 14)
        private static readonly IReadOnlyList<Severity> Severities = new[] { Severity.Critical, Severity.High, Severity.Medium, Severity.Low };

        // The repositories that share their name and project with another, worked out once per read, not per row
        public static IReadOnlySet<int> Twins(HomeOverview overview)
        {
            return RepositoryLabel.Twins(overview.Repositories.Select(repository => (repository.Id, repository.Name, repository.ProjectName)));
        }

        // The project, with the start of the Azure DevOps ID for a twin, as every page labels a repository (decision 9)
        public static string ProjectLine(RepositorySummary repository, IReadOnlySet<int> twins)
        {
            return RepositoryLabel.ProjectLine(repository.ProjectName, repository.AzureDevOpsId, twins.Contains(repository.Id));
        }

        // The newest run failed, whatever came before it (decision 24)
        public static bool IsFailed(RepositorySummary repository)
        {
            return repository.LatestScan?.Status == ScanRunStatus.Failed;
        }

        // The newest run started 7 days ago or more, whatever its status, or there is no run at all. A local folder is
        // never stale: it is only ever scanned by hand and cannot be scanned now (decision 24; Issue 3 design, decision 9a).
        // The start is read as UTC first, as SQL Server gives it back with no kind (Issue 6 plan, Review Focus 2).
        public static bool IsStale(RepositorySummary repository, DateTimeOffset now)
        {
            if (repository.IsLocal)
            {
                return false;
            }

            if (repository.LatestScan is not LatestScan scan)
            {
                return true;
            }

            return RelativeTime.AsUtc(scan.StartedUtc) <= now.UtcDateTime.AddDays(-StaleDays);
        }

        // The five cards, in Main.dc.html's order (decision 8)
        public static IReadOnlyList<StatCard> Cards(HomeOverview overview, DateTimeOffset now)
        {
            IReadOnlyList<RepositorySummary> repositories = overview.Repositories;
            int open = repositories.Sum(OpenOf);
            int failed = repositories.Count(IsFailed);
            int stale = repositories.Count(repository => IsStale(repository, now));

            return new[]
            {
                new StatCard("Open findings", Number(open), null, null, null,
                    open == 0 ? "Nothing open" : string.Create(CultureInfo.InvariantCulture, $"across {repositories.Count(repository => OpenOf(repository) > 0)} of {RepositoriesText(repositories.Count)}"),
                    HomeLinks.Findings()),
                SeverityCard("Critical", Severity.Critical, repositories.Select(repository => repository.OpenCritical).ToList()),
                SeverityCard("High", Severity.High, repositories.Select(repository => repository.OpenHigh).ToList()),
                new StatCard("Repositories scanned", Number(repositories.Count), null, null, null, ScannedLine(failed, stale), HomeLinks.Repositories),
                LastScanCard(overview, now)
            };
        }

        // The bar chart (decisions 11 to 15). Rows run most Critical first, then High, Medium and Low, then Repositories' order
        // (name, project, Azure DevOps ID), so they never swap places between re-reads. A segment is its count over the
        // largest repository's total, so the largest bar fills its row; a repository with nothing open keeps its row with
        // no segments, and with nothing open anywhere there is no largest total to divide by (Issue 6 plan, Review Focus 1).
        public static BarChart Bars(HomeOverview overview)
        {
            IReadOnlySet<int> twins = Twins(overview);
            int largest = overview.Repositories.Select(OpenOf).DefaultIfEmpty(0).Max();

            IReadOnlyList<BarRow> rows = overview.Repositories
                .OrderByDescending(repository => repository.OpenCritical)
                .ThenByDescending(repository => repository.OpenHigh)
                .ThenByDescending(repository => repository.OpenMedium)
                .ThenByDescending(repository => repository.OpenLow)
                .ThenBy(repository => repository.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(repository => repository.ProjectName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(repository => repository.AzureDevOpsId)
                .Select(repository => BarRowOf(repository, ProjectLine(repository, twins), largest))
                .ToList();

            IReadOnlyList<SeverityTotal> legend = Severities
                .Select(severity => new SeverityTotal(severity, overview.Repositories.Sum(repository => OpenOf(repository, severity))))
                .ToList();

            return new BarChart(legend, rows);
        }

        private static BarRow BarRowOf(RepositorySummary repository, string projectLine, int largest)
        {
            IReadOnlyList<BarSegment> segments = Severities
                .Where(severity => OpenOf(repository, severity) > 0)
                .Select(severity =>
                {
                    int count = OpenOf(repository, severity);
                    string label = string.Create(CultureInfo.InvariantCulture, $"{repository.Name}, {projectLine}, {severity}: {OpenFindingsText(count)}");
                    return new BarSegment(severity, count, 100.0 * count / largest, label, HomeLinks.Findings(repository.Id, severity));
                })
                .ToList();

            return new BarRow(repository.Id, repository.AzureDevOpsId, repository.Name, projectLine, OpenOf(repository), segments, HomeLinks.Findings(repository.Id));
        }

        // The donut (decisions 18 to 23). Each slice is its share of the ring less a gap, so the slices and gaps go once round
        // it. One slice alone is the whole ring, with no gap. A slice that is not zero is at least 4 px long, so a small
        // share can still be seen and hovered, and the difference comes off the largest. Nothing open means no slice, and no
        // share to divide by (Issue 6 plan, Review Focus 1).
        public static Donut Donut(HomeOverview overview)
        {
            int[] counts = { overview.OpenSecrets, overview.OpenPackages, overview.OpenCodePatterns };
            int total = counts.Sum();
            int drawn = counts.Count(count => count > 0);
            double[] lengths = new double[counts.Length];

            if (drawn == 1)
            {
                lengths[Array.FindIndex(counts, count => count > 0)] = DonutCircumference;
            }
            else if (drawn > 1)
            {
                double added = 0;
                for (int index = 0; index < counts.Length; index++)
                {
                    if (counts[index] > 0)
                    {
                        lengths[index] = (DonutCircumference * counts[index] / total) - DonutGap;
                        if (lengths[index] < DonutMinLength)
                        {
                            added += DonutMinLength - lengths[index];
                            lengths[index] = DonutMinLength;
                        }
                    }
                }

                // The first largest, so a tie always takes it from the same slice
                lengths[Array.IndexOf(counts, counts.Max())] -= added;
            }

            List<DonutSlice> slices = new List<DonutSlice>();
            double offset = 0;
            for (int index = 0; index < counts.Length; index++)
            {
                int percent = total == 0 ? 0 : (int)Math.Round(100.0 * counts[index] / total, MidpointRounding.AwayFromZero);
                slices.Add(new DonutSlice(Types[index].Type, Types[index].Label, counts[index], percent, lengths[index], offset, HomeLinks.Findings(type: Types[index].Type)));
                if (counts[index] > 0)
                {
                    offset += lengths[index] + (drawn > 1 ? DonutGap : 0);
                }
            }

            return new Donut(total, slices);
        }

        // "5 open findings", or "1 open finding"
        internal static string OpenFindingsText(int count)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{count} open {(count == 1 ? "finding" : "findings")}");
        }

        // One repository's open findings of one severity
        private static int OpenOf(RepositorySummary repository, Severity severity)
        {
            return severity switch
            {
                Severity.Critical => repository.OpenCritical,
                Severity.High => repository.OpenHigh,
                Severity.Medium => repository.OpenMedium,
                _ => repository.OpenLow
            };
        }

        // The Needs attention list (decisions 24 and 25): one line per repository per reason, Failed lines first, then Stale,
        // then Critical. Failed and Stale keep Repositories' order; Critical has the most first, then that order. A Failed
        // line opens the repository's runs, since a failure is explained by its run; Stale opens its findings; Critical
        // opens its Critical findings, which the line counts.
        public static IReadOnlyList<AttentionLine> NeedsAttention(HomeOverview overview, DateTimeOffset now)
        {
            IReadOnlySet<int> twins = Twins(overview);
            List<AttentionLine> lines = new List<AttentionLine>();

            foreach (RepositorySummary repository in overview.Repositories.Where(IsFailed))
            {
                DateTime started = repository.LatestScan!.StartedUtc;
                lines.Add(new AttentionLine(AttentionReason.Failed, repository.Id, repository.Name, ProjectLine(repository, twins),
                    $"Last scan failed {RelativeTime.Format(started, now)}. The error is in the scanner's log.", started, HomeLinks.Scans(repository.Id)));
            }

            foreach (RepositorySummary repository in overview.Repositories.Where(repository => IsStale(repository, now)))
            {
                DateTime? started = repository.LatestScan?.StartedUtc;
                // Whole days, rounded down: stale means 7 or more, so never fewer than 7, and never negative (decision 25)
                string text = started is DateTime start
                    ? string.Create(CultureInfo.InvariantCulture, $"Not scanned for {(int)(now.UtcDateTime - RelativeTime.AsUtc(start)).TotalDays} days")
                    : "Never scanned";
                lines.Add(new AttentionLine(AttentionReason.Stale, repository.Id, repository.Name, ProjectLine(repository, twins), text, started, HomeLinks.Findings(repository.Id)));
            }

            // OrderByDescending is a stable sort, so repositories with the same count keep Repositories' order
            foreach (RepositorySummary repository in overview.Repositories.Where(repository => repository.OpenCritical > 0).OrderByDescending(repository => repository.OpenCritical))
            {
                string text = string.Create(CultureInfo.InvariantCulture,
                    $"{repository.OpenCritical} Critical {(repository.OpenCritical == 1 ? "finding" : "findings")} open");
                lines.Add(new AttentionLine(AttentionReason.Critical, repository.Id, repository.Name, ProjectLine(repository, twins), text, null, HomeLinks.Findings(repository.Id, Severity.Critical)));
            }

            return lines;
        }

        // Open findings of every severity in one repository
        private static int OpenOf(RepositorySummary repository)
        {
            return repository.OpenCritical + repository.OpenHigh + repository.OpenMedium + repository.OpenLow;
        }

        // Critical or High: the count, with its badge, and how many repositories have any
        private static StatCard SeverityCard(string label, Severity severity, IReadOnlyList<int> counts)
        {
            int total = counts.Sum();
            int repositories = counts.Count(count => count > 0);
            string line = total == 0
                ? "None open"
                : "in " + RepositoriesText(repositories);
            return new StatCard(label, Number(total), null, severity, null, line, HomeLinks.Findings(severity: severity));
        }

        // "1 failed its last scan · 1 stale", each part left out at zero
        private static string ScannedLine(int failed, int stale)
        {
            List<string> parts = new List<string>();
            if (failed > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{failed} failed {(failed == 1 ? "its" : "their")} last scan"));
            }

            if (stale > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{stale} stale"));
            }

            return parts.Count == 0 ? "No failed or stale scans" : string.Join(" · ", parts);
        }

        // The newest run across every repository, by start, then the highest Id on a tie, as each repository's newest is
        // chosen (Issue 3 design, decision 8)
        private static StatCard LastScanCard(HomeOverview overview, DateTimeOffset now)
        {
            RepositorySummary? newest = overview.Repositories
                .Where(repository => repository.LatestScan is not null)
                .OrderByDescending(repository => repository.LatestScan!.StartedUtc)
                .ThenByDescending(repository => repository.LatestScan!.Id)
                .FirstOrDefault();
            if (newest?.LatestScan is not LatestScan scan)
            {
                return new StatCard("Last scan", "Never", null, null, null, "No scan has run yet", HomeLinks.Scans());
            }

            string line = newest.Name + " · " + ProjectLine(newest, Twins(overview));
            return new StatCard("Last scan", RelativeTime.Format(scan.StartedUtc, now), RelativeTime.Tooltip(scan.StartedUtc), null, scan.Status, line, HomeLinks.Scans());
        }

        private static string RepositoriesText(int count)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "repository" : "repositories")}");
        }

        private static string Number(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
