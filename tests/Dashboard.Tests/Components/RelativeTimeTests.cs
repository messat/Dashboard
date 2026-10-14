using System;
using Dashboard.Components.Shared;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The Repositories page's times: relative, whole units rounded down, with the absolute time in UTC for the tooltip
    // (Issue 3 design, decision 15)
    [TestFixture]
    public class RelativeTimeTests
    {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);

        [TestCase(0, 0, 0, 30, "just now")]
        [TestCase(0, 0, 0, 0, "just now")]
        [TestCase(0, 0, 1, 0, "1 min ago")]
        [TestCase(0, 0, 59, 59, "59 min ago")]
        [TestCase(0, 1, 0, 0, "1 h ago")]
        [TestCase(0, 7, 10, 0, "7 h ago")]
        [TestCase(0, 23, 59, 59, "23 h ago")]
        [TestCase(1, 0, 0, 0, "1 d ago")]
        [TestCase(9, 2, 0, 0, "9 d ago")]
        public void Format_GivesTheAgeInWholeUnits(int days, int hours, int minutes, int seconds, string expected)
        {
            DateTime started = Now.UtcDateTime - new TimeSpan(days, hours, minutes, seconds);

            Assert.That(RelativeTime.Format(started, Now), Is.EqualTo(expected));
        }

        // A clock a little ahead of the page's must not read as a time in the future
        [Test]
        public void Format_ATimeAfterNow_IsJustNow()
        {
            Assert.That(RelativeTime.Format(Now.UtcDateTime.AddSeconds(20), Now), Is.EqualTo("just now"));
        }

        // SQL Server gives datetime2 back with DateTimeKind.Unspecified: read as local time, every age would be off by the
        // UTC offset in summer (Issue 3 plan, Review Focus 1)
        [Test]
        public void Format_AnUnspecifiedKind_IsReadAsUtc()
        {
            DateTime started = new DateTime(2026, 10, 14, 4, 50, 0, DateTimeKind.Unspecified);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(RelativeTime.Format(started, Now), Is.EqualTo("7 h ago"));
                Assert.That(RelativeTime.Tooltip(started), Is.EqualTo("2026-10-14 04:50 UTC"));
            }
        }

        [Test]
        public void Tooltip_GivesTheTimeInUtc()
        {
            Assert.That(RelativeTime.Tooltip(new DateTime(2026, 10, 12, 2, 5, 0, DateTimeKind.Utc)), Is.EqualTo("2026-10-12 02:05 UTC"));
        }

        [Test]
        public void Tooltip_ALocalTime_IsGivenInUtc()
        {
            DateTime utc = new DateTime(2026, 10, 12, 2, 5, 0, DateTimeKind.Utc);

            Assert.That(RelativeTime.Tooltip(utc.ToLocalTime()), Is.EqualTo("2026-10-12 02:05 UTC"));
        }
    }
}
