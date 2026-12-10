using System;
using Dashboard.Components.Shared;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // How long a scan run took, as the Scan activity page's Duration column writes it (Issue 4 design, decision 7)
    [TestFixture]
    public class DurationTests
    {
        private static readonly DateTime Started = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc);

        // m:ss under an hour and h:mm:ss from an hour up, in whole seconds rounded down. Hours are not wrapped at 24, and a
        // run that seems to end before it started, stamped by two clocks that disagree, took 0:00 (Issue 4 plan, Review
        // Focus 5).
        [TestCase(0, 0, 3, 0, "0:03")]
        [TestCase(0, 2, 31, 900, "2:31")]
        [TestCase(1, 2, 3, 0, "1:02:03")]
        [TestCase(26, 3, 4, 0, "26:03:04")]
        [TestCase(0, 0, -5, 0, "0:00")]
        public void Format_FormatsEachLength(int hours, int minutes, int seconds, int milliseconds, string expected)
        {
            DateTime completed = Started + new TimeSpan(0, hours, minutes, seconds, milliseconds);

            Assert.That(Duration.Format(Started, completed), Is.EqualTo(expected));
        }

        // A Running run has no CompletedUtc, and the cell shows its own mark for it
        [Test]
        public void Format_WithNoCompletedUtc_IsNull()
        {
            Assert.That(Duration.Format(Started, null), Is.Null);
        }

        // SQL Server gives datetime2 back with DateTimeKind.Unspecified: both ends come back so, and their gap is the same
        [Test]
        public void Format_TimesOfUnspecifiedKind_GiveTheirGap()
        {
            DateTime started = new DateTime(2026, 10, 14, 5, 0, 0, DateTimeKind.Unspecified);
            DateTime completed = new DateTime(2026, 10, 14, 5, 0, 48, DateTimeKind.Unspecified);

            Assert.That(Duration.Format(started, completed), Is.EqualTo("0:48"));
        }
    }
}
