using System;
using System.Globalization;

namespace Dashboard.Components.Shared
{
    // How the pages write a time: relative, in whole units rounded down, with the absolute time in UTC for a tooltip
    // (Issue 3 design, decision 15)
    public static class RelativeTime
    {
        public static string Format(DateTime utc, DateTimeOffset now)
        {
            TimeSpan age = now.UtcDateTime - AsUtc(utc);

            // A run stamped by a clock a little ahead of this one reads as just now, not as a time to come
            if (age < TimeSpan.FromMinutes(1))
            {
                return "just now";
            }

            if (age < TimeSpan.FromHours(1))
            {
                return string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalMinutes} min ago");
            }

            if (age < TimeSpan.FromDays(1))
            {
                return string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalHours} h ago");
            }

            return string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays} d ago");
        }

        public static string Tooltip(DateTime utc)
        {
            return AsUtc(utc).ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        }

        // SQL Server gives datetime2 back as Unspecified, and RepoScanner writes every time in UTC, so Unspecified is UTC:
        // read as local time, every age would be off by the UTC offset in summer (Issue 3 plan, Review Focus 1). ShortDate
        // reads the date it writes the same way.
        internal static DateTime AsUtc(DateTime time)
        {
            return time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time.ToUniversalTime();
        }
    }
}
