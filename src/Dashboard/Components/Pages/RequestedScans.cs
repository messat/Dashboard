using System;
using System.Collections.Generic;
using System.Linq;
using Dashboard.Data;

namespace Dashboard.Components.Pages
{
    // The repositories whose Scan now was sent from this page and whose scan run has not appeared yet: held by the page
    // only, for the person who clicked, so a reload or another user sees the database's state (Issue 3 design, decision
    // 3). One per page. Pure: the page passes the time in, so the 2 minutes run on its injected clock.
    public sealed class RequestedScans
    {
        // With no new scan run by then the row goes back to the database's state (decision 4)
        internal static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(2);

        private readonly Dictionary<int, Request> _requests = new Dictionary<int, Request>();

        // A request starts at a sent click, remembering the newest scan run the row had then, or none (decision 5). A
        // second click on the same repository starts again, as decision 6 allows.
        public void Start(int repositoryId, int? latestScanIdAtClick, DateTimeOffset now)
        {
            _requests[repositoryId] = new Request(latestScanIdAtClick, now);
        }

        public bool IsRequested(int repositoryId)
        {
            return _requests.ContainsKey(repositoryId);
        }

        public DateTimeOffset? RequestedAt(int repositoryId)
        {
            return _requests.TryGetValue(repositoryId, out Request? request) ? request.At : null;
        }

        // Called with each re-read's rows. Ends each request whose scan run has appeared, and gives up on each that has
        // waited GiveUpAfter without one, returning those so the page can say so once each.
        public IReadOnlyList<int> Update(IReadOnlyList<RepositorySummary> rows, DateTimeOffset now)
        {
            Dictionary<int, RepositorySummary> byId = rows.ToDictionary(row => row.Id);
            List<int> gaveUp = new List<int>();

            foreach (KeyValuePair<int, Request> entry in _requests.ToList())
            {
                // A repository gone from the list has no row to show Requested on, nor a bar to name
                if (!byId.TryGetValue(entry.Key, out RepositorySummary? row))
                {
                    _requests.Remove(entry.Key);
                    continue;
                }

                // Ended by a newest run that is not the one at the click, or one that is Running, as the nightly job's
                // would be: the scanner skips the request then anyway. IDs, not times, since the scanner's clock and
                // this one can differ (decision 5).
                bool ended = row.LatestScan?.Id != entry.Value.LatestScanIdAtClick || row.LatestScan?.Status == ScanRunStatus.Running;
                if (ended)
                {
                    _requests.Remove(entry.Key);
                }
                else if (now - entry.Value.At >= GiveUpAfter)
                {
                    _requests.Remove(entry.Key);
                    gaveUp.Add(entry.Key);
                }
            }

            return gaveUp;
        }

        private sealed record Request(int? LatestScanIdAtClick, DateTimeOffset At);
    }
}
