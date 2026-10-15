using System;
using System.Globalization;

namespace Dashboard.Components.Shared
{
    // How the Findings page writes a date: "24 Sep", or "24 Sep 2025" when the year is not this year, with the UTC time in a
    // tooltip from RelativeTime.Tooltip. Day and month by the calendar of UTC, which is how every time in this system is
    // stored (Issue 5 design, decision 20; DASH-ADR-001).
    public static class ShortDate
    {
        // The invariant culture, so the month is "Sep" whatever language the server runs in; the day has no leading zero.
        // This year is the year of nowUtc, which the page takes from the injected clock.
        public static string Format(DateTime utc, DateTime nowUtc)
        {
            DateTime date = RelativeTime.AsUtc(utc);
            string format = date.Year == RelativeTime.AsUtc(nowUtc).Year ? "d MMM" : "d MMM yyyy";
            return date.ToString(format, CultureInfo.InvariantCulture);
        }
    }
}
