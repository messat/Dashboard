using System.Collections.Generic;
using System.Linq;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Dashboard.Tests.Components
{
    // Home's links are plain links: nothing on a link, or inside one, answers a click, a mouse button or a key, so Enter
    // follows it once, a middle click opens a new tab, and it works before the circuit connects (Issue 6 plan, Review Focus
    // 5). Fluent's tooltip listens for its own dialogtoggle, which is not one of these.
    internal static class LinkHandlers
    {
        private static readonly HashSet<string> ClickAndKeyEvents = new HashSet<string>
        {
            "blazor:onclick",
            "blazor:onauxclick",
            "blazor:ondblclick",
            "blazor:onmousedown",
            "blazor:onmouseup",
            "blazor:onkeydown",
            "blazor:onkeyup",
            "blazor:onkeypress"
        };

        // The click and key handlers Blazor put on a link or anything inside one, by event name
        public static IReadOnlyList<string> In<TComponent>(IRenderedComponent<TComponent> component) where TComponent : IComponent
        {
            return component.FindAll("a, a *")
                .SelectMany(element => element.Attributes)
                .Select(attribute => attribute.Name)
                .Where(ClickAndKeyEvents.Contains)
                .ToList();
        }
    }
}
