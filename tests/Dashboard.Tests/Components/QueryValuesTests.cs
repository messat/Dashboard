using System;
using Dashboard.Components.Shared;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The values a page reads from its URL and writes back: an Id, digits only, and enum names, by name ignoring case and
    // never by number, in the enum's order, each once (Issue 4a design, decision 8; Issue 4 plan, Review Focus 1)
    [TestFixture]
    public class QueryValuesTests
    {
        // A hand-edited or stale link must not break the page: a sign, a space, a decimal point or a word is no Id
        [TestCase("3", 3)]
        [TestCase("-3", null)]
        [TestCase(" 3", null)]
        [TestCase("3.0", null)]
        [TestCase("abc", null)]
        [TestCase("", null)]
        [TestCase(null, null)]
        public void ParseId_EachValue_IsAnIdForDigitsOnly(string? value, int? expected)
        {
            Assert.That(QueryValues.ParseId(value), Is.EqualTo(expected));
        }

        [TestCase("failed")]
        [TestCase("Failed")]
        [TestCase("FAILED")]
        public void ParseNames_AnyCase_IsTheStatus(string name)
        {
            Assert.That(QueryValues.ParseNames<ScanRunStatus>(new[] { name }), Is.EqualTo(new[] { ScanRunStatus.Failed }));
        }

        // "1" is no status, though Enum.TryParse would take it for Completed
        [Test]
        public void ParseNames_ANumberOrAnUnknownName_IsIgnored()
        {
            Assert.That(QueryValues.ParseNames<ScanRunStatus>(new[] { "1", "Nope", "Running" }), Is.EqualTo(new[] { ScanRunStatus.Running }));
        }

        // The query and the URL take the statuses in the enum's order, whichever order the link gave them in
        [Test]
        public void ParseNames_OutOfOrderAndRepeated_AreInTheEnumsOrderEachOnce()
        {
            Assert.That(QueryValues.ParseNames<ScanRunStatus>(new[] { "Failed", "Running", "failed" }), Is.EqualTo(new[] { ScanRunStatus.Running, ScanRunStatus.Failed }));
        }

        // No status key in the URL
        [Test]
        public void ParseNames_Null_IsEmpty()
        {
            Assert.That(QueryValues.ParseNames<ScanRunStatus>(null), Is.Empty);
        }

        [Test]
        public void Names_AreTheNamesInTheOrderGiven()
        {
            Assert.That(QueryValues.Names(new[] { ScanRunStatus.Running, ScanRunStatus.Failed }), Is.EqualTo(new[] { "Running", "Failed" }));
        }

        // Null, so the key leaves the URL rather than staying with no value
        [Test]
        public void Names_OfNone_IsNull()
        {
            Assert.That(QueryValues.Names(Array.Empty<ScanRunStatus>()), Is.Null);
        }
    }
}
