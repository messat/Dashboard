using System.Diagnostics;
using Bunit;
using Dashboard.Components.Pages;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The template's error page, which the app shows outside Development (Program.MapPipeline's UseExceptionHandler)
    [TestFixture]
    public class ErrorTests
    {
        [Test]
        public void Render_OutsideARequest_ShowsNoRequestId()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<Error> error = context.Render<Error>();

                Assert.That(error.Markup, Does.Not.Contain("Request ID"));
            }
        }

        [Test]
        public void Render_DuringARequest_ShowsItsRequestId()
        {
            // The page takes the request ID from the current activity, as ASP.NET Core starts one per request
            using (Activity request = new Activity("error-page-test").Start())
            {
                using (BunitContext context = FluentTestContext.Create())
                {
                    IRenderedComponent<Error> error = context.Render<Error>();

                    Assert.That(error.Find("code").TextContent, Is.EqualTo(request.Id));
                }
            }
        }
    }
}
