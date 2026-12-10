using System.Collections.Generic;
using Microsoft.AspNetCore.Components;

namespace Dashboard.Tests.Components
{
    // A navigation manager that holds each navigation back, as a real circuit does until the browser answers: an address
    // written is recorded and the current address does not move until the test releases it, oldest first, raising
    // LocationChanged as the browser's answer does. bUnit's own navigation manager moves at once, so with it the page's own
    // write comes back before the next click and the lost click cannot show (Issue 4a design, decision 11).
    internal sealed class HeldNavigationManager : NavigationManager
    {
        private readonly List<string> _held = new List<string>();

        // At the Scan activity page, as the nav item or a link opens it, or at the page whose path a test gives
        public HeldNavigationManager(string path = "/scans")
        {
            Initialize("http://localhost/", "http://localhost" + path);
        }

        // The addresses navigated to and not yet released, oldest first, each in the absolute, escaped form the browser
        // hands back
        public IReadOnlyList<string> Held
        {
            get
            {
                return _held;
            }
        }

        // The browser's answer to the oldest navigation: the address moves there and the page hears of it, as a navigation
        // the page made, not a link intercepted
        public void ReleaseNext()
        {
            string address = _held[0];
            _held.RemoveAt(0);
            Uri = address;
            NotifyLocationChanged(isInterceptedLink: false);
        }

        // A link, the nav item or Back used in the browser while navigations are held: the browser applied it before the
        // held ones, so it arrives first, at once, and the held ones stay held, to arrive after it (Issue 4a design,
        // decision 9)
        public void FollowLink(string uri)
        {
            Uri = ToAbsoluteUri(uri).AbsoluteUri;
            NotifyLocationChanged(isInterceptedLink: true);
        }

        // Recorded only: the address stays where it is until the test releases this one
        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            _held.Add(ToAbsoluteUri(uri).AbsoluteUri);
        }
    }
}
