using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Shared;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The type's 16 px icon before a finding's name, named for screen readers as the mockup names it (Issue 5 design,
    // decision 17)
    [TestFixture]
    public class FindingTypeIconTests
    {
        [TestCase(ScannerType.Secret, "Secret")]
        [TestCase(ScannerType.Package, "Package")]
        [TestCase(ScannerType.CodePattern, "Code pattern")]
        public void Render_IsAnImageNamedByTheTypesLabel(ScannerType type, string label)
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<FindingTypeIcon> icon = context.Render<FindingTypeIcon>(parameters => parameters.Add(component => component.Type, type));

                IElement element = icon.Find("[role='img']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(element.GetAttribute("aria-label"), Is.EqualTo(label));
                    // Fluent draws its icons aria-hidden, which would hide the name from a screen reader
                    Assert.That(element.GetAttribute("aria-hidden"), Is.EqualTo("false"));
                    Assert.That(icon.FindAll("[role='img']"), Has.Count.EqualTo(1));
                }
            }
        }

        // Each type has its own icon, so the three never look alike
        [Test]
        public void Render_EachTypeHasItsOwnDrawing()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                string Drawing(ScannerType type)
                {
                    return context.Render<FindingTypeIcon>(parameters => parameters.Add(component => component.Type, type)).Markup;
                }

                Assert.That(new[] { Drawing(ScannerType.Secret), Drawing(ScannerType.Package), Drawing(ScannerType.CodePattern) }, Is.Unique);
            }
        }
    }
}
