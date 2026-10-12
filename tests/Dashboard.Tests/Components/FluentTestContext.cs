using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Dashboard.Tests.Components
{
    // A bUnit context that can render Fluent UI components without a browser: Fluent's services registered, and
    // JavaScript calls answered with defaults rather than failing the test (Issue 1 plan, Task 2)
    internal static class FluentTestContext
    {
        public static BunitContext Create()
        {
            BunitContext context = new BunitContext();
            context.Services.AddFluentUIComponents();
            context.JSInterop.Mode = JSRuntimeMode.Loose;
            return context;
        }
    }
}
