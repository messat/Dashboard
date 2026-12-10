using Bunit;
using Microsoft.AspNetCore.Components;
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

        // The app renders every page interactively on the server (Issue 1 design, decision 4); Fluent's layout asks which
        // renderer it is on, which bUnit leaves unset. Call it after the test's own services are registered: reaching the
        // renderer builds bUnit's services, after which none can be added.
        public static void UseInteractiveServer(BunitContext context)
        {
            context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
        }
    }
}
