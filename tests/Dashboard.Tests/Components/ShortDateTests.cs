using System;
using Dashboard.Components.Shared;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The date the Findings page's First seen and a Suppressed status write: "24 Sep", with the year when it is not this
    // year, in UTC (Issue 5 design, decisions 20 and 21)
    [TestFixture]
    public class ShortDateTests
    {
        private static readonly DateTime Now = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);

        // The same year as now has none, another year has it, and a day below 10 has no leading zero
        [TestCase(2026, 9, 24, "24 Sep")]
        [TestCase(2026, 10, 3, "3 Oct")]
        [TestCase(2026, 1, 1, "1 Jan")]
        [TestCase(2026, 12, 31, "31 Dec")]
        [TestCase(2025, 9, 24, "24 Sep 2025")]
        [TestCase(2025, 12, 31, "31 Dec 2025")]
        [TestCase(2027, 1, 1, "1 Jan 2027")]
        public void Format_ThisYearAndAnother(int year, int month, int day, string expected)
        {
            DateTime stored = new DateTime(year, month, day, 2, 3, 0, DateTimeKind.Utc);

            Assert.That(ShortDate.Format(stored, Now), Is.EqualTo(expected));
        }

        // SQL Server gives datetime2 back with DateTimeKind.Unspecified, which is UTC here: read as local time, this
        // 23:30 on 31 December would be on 1 January in a zone ahead of UTC (Issue 3 plan, Review Focus 1)
        [Test]
        public void Format_AnUnspecifiedKind_IsReadAsUtc()
        {
            DateTime stored = new DateTime(2025, 12, 31, 23, 30, 0, DateTimeKind.Unspecified);
            DateTime nowUtc = new DateTime(2026, 1, 1, 0, 10, 0, DateTimeKind.Utc);

            Assert.That(ShortDate.Format(stored, nowUtc), Is.EqualTo("31 Dec 2025"));
        }

        // A time of Local kind is taken back to UTC first, so the zone the server runs in never moves the day
        [Test]
        public void Format_ALocalKind_IsGivenInUtc()
        {
            DateTime utc = new DateTime(2026, 9, 24, 2, 3, 0, DateTimeKind.Utc);

            Assert.That(ShortDate.Format(utc.ToLocalTime(), Now), Is.EqualTo("24 Sep"));
        }

        // The month's name is English whatever the server's culture, as every time on the pages is
        [Test]
        [SetCulture("fr-FR")]
        public void Format_InAnotherCulture_StaysInEnglish()
        {
            DateTime stored = new DateTime(2025, 2, 24, 2, 3, 0, DateTimeKind.Utc);

            Assert.That(ShortDate.Format(stored, Now), Is.EqualTo("24 Feb 2025"));
        }
    }
}
