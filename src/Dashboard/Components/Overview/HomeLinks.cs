using System.Collections.Generic;
using System.Globalization;
using Dashboard.Data;

namespace Dashboard.Components.Overview
{
    // Every address on Home, written in one place with the keys and names the Findings page and Scan activity read: repo is
    // the Repositories.Id, and severity and type are the enum names, as Findings parses them (Issue 6 design, decision 10;
    // Issue 5 design, decision 27; Issue 4 design, decision 11). A test reads each back through those pages.
    public static class HomeLinks
    {
        public const string Repositories = "/repositories";

        // The Findings page with these filters, in the order repo, severity, type; with none, every open finding
        public static string Findings(int? repositoryId = null, Severity? severity = null, ScannerType? type = null)
        {
            List<string> filters = new List<string>();
            if (repositoryId is int id)
            {
                filters.Add(string.Create(CultureInfo.InvariantCulture, $"repo={id}"));
            }

            if (severity is Severity filteredSeverity)
            {
                filters.Add("severity=" + filteredSeverity);
            }

            if (type is ScannerType filteredType)
            {
                filters.Add("type=" + filteredType);
            }

            return filters.Count == 0 ? "/findings" : "/findings?" + string.Join("&", filters);
        }

        // Scan activity, for one repository's runs or for every run
        public static string Scans(int? repositoryId = null)
        {
            return repositoryId is int id ? string.Create(CultureInfo.InvariantCulture, $"/scans?repo={id}") : "/scans";
        }
    }
}
