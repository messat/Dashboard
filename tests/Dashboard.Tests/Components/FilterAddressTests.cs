using System.Collections.Generic;
using System.Linq;
using Dashboard.Components.Shared;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The page's filters written to the address bar, and its own writes known when they come back, against a navigation
    // manager that holds each write back until the test releases it, as a circuit does until the browser answers (Issue
    // 4a design, decisions 9 to 11; Issue 4a plan, Review Focus 1 and 2)
    [TestFixture]
    public class FilterAddressTests
    {
        // Three chips pressed one after another, Running, then Failed, then Completed, each address with the statuses in the
        // enum's order, as Scan activity writes them
        private static readonly IReadOnlyDictionary<string, object?> A = Statuses("Running");
        private static readonly IReadOnlyDictionary<string, object?> B = Statuses("Running", "Failed");
        private static readonly IReadOnlyDictionary<string, object?> C = Statuses("Running", "Completed", "Failed");

        // Echoes come back in the order written, each the page's own
        [Test]
        public void IsOwnEcho_EachWriteEchoedInOrder_IsAnEcho()
        {
            HeldNavigationManager navigation = new HeldNavigationManager();
            FilterAddress address = new FilterAddress(navigation);
            address.Write(A);
            address.Write(B);
            address.Write(C);

            navigation.ReleaseNext();
            bool first = address.IsOwnEcho();
            navigation.ReleaseNext();
            bool second = address.IsOwnEcho();
            navigation.ReleaseNext();
            bool third = address.IsOwnEcho();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first, Is.True);
                Assert.That(second, Is.True);
                Assert.That(third, Is.True);
            }
        }

        // The echo of the first write comes back after two more were written, as with clicks faster than a round trip: it
        // is the page's own, and only it is forgotten, so the next echo is still known
        [Test]
        public void IsOwnEcho_AnOlderEchoAfterNewerWrites_IsAnEchoAndForgetsOnlyUpToIt()
        {
            HeldNavigationManager navigation = new HeldNavigationManager();
            FilterAddress address = new FilterAddress(navigation);
            address.Write(A);
            address.Write(B);
            address.Write(C);

            navigation.ReleaseNext();
            bool atA = address.IsOwnEcho();
            navigation.ReleaseNext();
            bool atB = address.IsOwnEcho();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atA, Is.True);
                Assert.That(atB, Is.True);
            }
        }

        // The page asked again at the address it opened at, which it never wrote, while its write is still on its way: not
        // an echo, and the write is still known when it comes back
        [Test]
        public void IsOwnEcho_AnAddressNeverWritten_IsNotAnEcho()
        {
            HeldNavigationManager navigation = new HeldNavigationManager();
            FilterAddress address = new FilterAddress(navigation);
            address.Write(A);

            bool atTheStart = address.IsOwnEcho();
            navigation.ReleaseNext();
            bool atA = address.IsOwnEcho();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atTheStart, Is.False);
                Assert.That(atA, Is.True);
            }
        }

        // A link or the nav item followed while the page's own writes are still coming back: it is not mistaken for an
        // echo, so the page takes its filters, and the echoes after it are still known (Review Focus 1). The link is
        // navigated to before the writes only so that it is released first: the held manager releases in the order
        // navigated, and the writes are made at the same address either way, since the link has not yet come back.
        [Test]
        public void IsOwnEcho_ALinkBetweenEchoes_IsNotAnEchoAndKeepsTheRest()
        {
            HeldNavigationManager navigation = new HeldNavigationManager();
            FilterAddress address = new FilterAddress(navigation);
            navigation.NavigateTo("/scans?repo=2");
            address.Write(A);
            address.Write(B);

            navigation.ReleaseNext();
            bool atTheLink = address.IsOwnEcho();
            navigation.ReleaseNext();
            bool atA = address.IsOwnEcho();
            navigation.ReleaseNext();
            bool atB = address.IsOwnEcho();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atTheLink, Is.False);
                Assert.That(atA, Is.True);
                Assert.That(atB, Is.True);
            }
        }

        // The same filters written twice before the first comes back: the browser is already on its way there
        [Test]
        public void Write_WhereTheBrowserWillEndUp_DoesNotNavigate()
        {
            HeldNavigationManager navigation = new HeldNavigationManager();
            FilterAddress address = new FilterAddress(navigation);

            address.Write(A);
            address.Write(A);

            Assert.That(navigation.Held, Is.EqualTo(new[] { "http://localhost/scans?status=Running" }));
        }

        // A chip pressed and pressed again before the first write comes back: the browser will end at ?status=Running, so
        // the bare address, though it is where the page opened and still the current address, must be written (Review
        // Focus 2)
        [Test]
        public void Write_BackToTheStartingAddress_Navigates()
        {
            HeldNavigationManager navigation = new HeldNavigationManager();
            FilterAddress address = new FilterAddress(navigation);

            address.Write(A);
            address.Write(Statuses());

            Assert.That(navigation.Held, Is.EqualTo(new[] { "http://localhost/scans?status=Running", "http://localhost/scans" }));
        }

        // Only a write whose echo never comes stays remembered, and at most twenty are: the oldest goes first (decision 10)
        [Test]
        public void Write_PastTwentyRemembered_ForgetsTheOldest()
        {
            HeldNavigationManager navigation = new HeldNavigationManager();
            FilterAddress address = new FilterAddress(navigation);
            foreach (int repositoryId in Enumerable.Range(1, FilterAddress.Remembered + 1))
            {
                address.Write(new Dictionary<string, object?> { ["repo"] = repositoryId });
            }

            navigation.ReleaseNext();
            bool atTheFirst = address.IsOwnEcho();
            navigation.ReleaseNext();
            bool atTheSecond = address.IsOwnEcho();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(navigation.Held, Has.Count.EqualTo(FilterAddress.Remembered - 1));
                Assert.That(atTheFirst, Is.False);
                Assert.That(atTheSecond, Is.True);
            }
        }

        // The query Scan activity writes for these statuses: no repository, and no status key when none is given
        private static IReadOnlyDictionary<string, object?> Statuses(params string[] names)
        {
            return new Dictionary<string, object?>
            {
                ["repo"] = null,
                ["status"] = names.Length == 0 ? null : names
            };
        }
    }
}
