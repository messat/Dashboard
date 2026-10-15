using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Components;

namespace Dashboard.Components.Shared
{
    // A page's filters written to the address bar, and the page's own writes known when they come back. In a circuit the
    // page's write reaches the browser and comes back a round trip later as a navigation, with the query values it wrote.
    // With filter clicks faster than that, an early echo looked like a new filter and overwrote a later click, which was
    // lost. The page writes through Write, which remembers each address written, and asks IsOwnEcho first whenever its
    // query values are set: an address it wrote is its own, whatever its filters are by then, and is ignored. A link or the
    // nav item never matches one, so its filters are still taken (Issue 4a design, decisions 9 and 10; Issue 4 plan,
    // Review Focus 2). The page owns one, made with the NavigationManager injected into it.
    public sealed class FilterAddress
    {
        // Every write echoes once, so the list empties itself; the cap only guards a write whose echo never comes, such as
        // one made as the circuit dropped (decision 10; Issue 4a design, Known limitations)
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
        // twice. A link or the nav item between echoes is no echo and forgets nothing, so the echoes after it are still
        // known (Issue 4a plan, Review Focus 1).
        public bool IsOwnEcho()
        {
            int index = _written.FindIndex(written => string.Equals(written, _navigation.Uri, StringComparison.Ordinal));
            if (index < 0)
            {
                return false;
            }

            // It, and every address written before it: those came back first, or never will
            _written.RemoveRange(0, index + 1);
            return true;
        }
    }
}
