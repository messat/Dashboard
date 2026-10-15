using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Components;

namespace Dashboard.Components.Shared
{
    // A page's filters written to the address bar, and the page's own writes known when they come back. In a circuit the
    // page's write reaches the browser and comes back a round trip later as a navigation, with the query values it wrote.
    // With filter clicks faster than that, an early echo looked like a new filter and overwrote a later click, which was
    // lost. The page writes through Write, which remembers each address written, and asks IsOwnEcho first whenever its
    // query values are set: an address it wrote is its own, whatever its filters are by then, and is ignored. A link, the
    // nav item or Back never matches one, so its filters are still taken, and the writes still on its way are forgotten,
    // to be taken as they arrive (Issue 4a design, decisions 9 and 10; Issue 4 plan, Review Focus 2). The page owns one,
    // made with the NavigationManager injected into it.
    public sealed class FilterAddress
    {
        // Every write echoes once, and a navigation from outside empties the list, so it empties itself; the cap only guards
        // writes whose echoes never come, such as ones made as the circuit dropped, with no navigation from outside after
        // them (decision 10)
        internal const int Remembered = 20;

        private readonly NavigationManager _navigation;

        // The addresses written and not yet seen back, oldest first
        private readonly List<string> _written = new List<string>();

        public FilterAddress(NavigationManager navigation)
        {
            _navigation = navigation;
        }

        // Writes the page's filters as the current address with this query, a key with a null value left out
        public void Write(IReadOnlyDictionary<string, object?> query)
        {
            string address = _navigation.GetUriWithQueryParameters(query);

            // Where the browser will end up: the newest address still on its way back, or the current address when none is.
            // Not merely the last one written: after a link the browser is somewhere else, and a chip pressed and pressed
            // again goes back to the address the page opened at, which it never wrote (Issue 4a plan, Review Focus 2).
            string endingAt = _written.Count > 0 ? _written[^1] : _navigation.Uri;
            if (string.Equals(address, endingAt, StringComparison.Ordinal))
            {
                return;
            }

            // Remembered before navigating: a navigation manager that moves at once, as bUnit's does, brings the echo back
            // inside NavigateTo
            _written.Add(address);
            if (_written.Count > Remembered)
            {
                _written.RemoveAt(0);
            }

            // In place of the last history entry, so Back leaves the page rather than undoing filters one by one (Issue 4
            // design, decision 11)
            _navigation.NavigateTo(address, replace: true);
        }

        // Whether the current address is one the page wrote and has not yet seen back. Matched on the exact address
        // written, the oldest first, since echoes come back in the order written: an address written twice comes back
        // twice.
        public bool IsOwnEcho()
        {
            int index = _written.FindIndex(written => string.Equals(written, _navigation.Uri, StringComparison.Ordinal));
            if (index < 0)
            {
                // A link, the nav item or Back. The circuit hands the server navigations in the order the browser applied
                // them, so the browser applied this one first, and any write still on its way lands after it, where the
                // browser ends. Every one is forgotten, so each is taken as it arrives, as a link is, and the page follows
                // the browser rather than keeping this one's filters under a later address (Issue 4a design, decision 9;
                // Issue 4a plan, Review Focus 1).
                _written.Clear();
                return false;
            }

            // It, and every address written before it: those came back first, or never will
            _written.RemoveRange(0, index + 1);
            return true;
        }
    }
}
