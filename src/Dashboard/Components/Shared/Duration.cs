using System;
using System.Globalization;

namespace Dashboard.Components.Shared
{
    // How long a scan run took, as the Scan activity page's Duration column writes it: m:ss under an hour, h:mm:ss from an
    // hour up, in whole seconds rounded down (Issue 4 design, decision 7)
    public static class Duration
    {
        // Null while the run has no CompletedUtc, which is every Running run: the page draws its own mark for that. Both
        // times come from the same row, so they share a kind (Unspecified from SQL Server), and DateTime's subtraction
        // ignores the kind, so neither needs converting.
        public static string? Format(DateTime startedUtc, DateTime? completedUtc)
        {
            if (completedUtc is not DateTime completed)
            {
                return null;
            }

            // A gap below zero means two clocks that disagree, the scanner's and the database's: 0:00 rather than a
            // negative time (Issue 4 plan, Review Focus 5). Whole ticks divided, so the seconds are rounded down.
            long seconds = Math.Max(0, (completed - startedUtc).Ticks / TimeSpan.TicksPerSecond);
            long hours = seconds / 3600;
            long minutes = seconds % 3600 / 60;
            long rest = seconds % 60;

            // Hours are not wrapped at 24: a run over a day long shows 26:03:04, not 2:03:04
            return hours > 0
                ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{rest:00}")
                : string.Create(CultureInfo.InvariantCulture, $"{minutes}:{rest:00}");
        }
    }
}
