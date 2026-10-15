using Dashboard.Components.Shared;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // What the finding's page goes back to: the Findings page as the person last left it in this circuit (Issue 5 design,
    // decision 35)
    [TestFixture]
    public class FindingsListAddressTests
    {
        // A finding opened from a pasted link, with no list visited first, goes back to the bare list
        [Test]
        public void Address_StartsAtTheBareList()
        {
            FindingsListAddress address = new FindingsListAddress();

            Assert.That(address.Address, Is.EqualTo("/findings"));
        }

        [Test]
        public void Remember_KeepsTheLatest()
        {
            FindingsListAddress address = new FindingsListAddress();

            address.Remember("findings?severity=Critical");
            address.Remember("findings?repo=3&status=All&q=azure");

            Assert.That(address.Address, Is.EqualTo("/findings?repo=3&status=All&q=azure"));
        }

        // The Findings page hands over the address relative to the base, which has no slash; a slash first changes nothing, and
        // however many there are the address stays on this site, since it is only ever followed from the finding's page. A
        // backslash counts as a slash: browsers read "/\host" and "\\host" as another site's address, as they read "//host".
        [TestCase("findings?status=All", "/findings?status=All")]
        [TestCase("/findings?status=All", "/findings?status=All")]
        [TestCase("//elsewhere.example/findings", "/elsewhere.example/findings")]
        [TestCase(@"\\elsewhere.example/findings", "/elsewhere.example/findings")]
        [TestCase(@"/\elsewhere.example/findings", "/elsewhere.example/findings")]
        [TestCase(@"\/elsewhere.example/findings", "/elsewhere.example/findings")]
        [TestCase("findings", "/findings")]
        public void Remember_GivesAnAddressOnThisSite(string relativeAddress, string expected)
        {
            FindingsListAddress address = new FindingsListAddress();

            address.Remember(relativeAddress);

            Assert.That(address.Address, Is.EqualTo(expected));
        }
    }
}
