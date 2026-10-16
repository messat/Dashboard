using System.IO;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // Home's links are plain <a> elements, which Fluent UI Blazor 5.0.0 gives no focus ring of its own: it styles
    // :focus-visible only on its own components. So each Home stylesheet whose component draws links gives them Fluent's
    // focus ring itself, or a keyboard user sees the browser's ring on some links and Fluent's on others (Issue 6 design,
    // decisions 7 and 15; DASH-ADR-002, 2026-10-13 amendment; Issue 6 final review)
    [TestFixture]
    public class HomeStylesheetsTests
    {
        [TestCase("StatCards.razor.css")]
        [TestCase("RepositoryBars.razor.css")]
        [TestCase("TypeDonut.razor.css")]
        [TestCase("NeedsAttention.razor.css")]
        public void Stylesheet_GivesItsLinksFluentsFocusRing(string stylesheet)
        {
            string css = File.ReadAllText(Path.Combine(RepositoryRoot.FullPath, "src", "Dashboard", "Components", "Overview", stylesheet));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(css, Does.Contain(":focus-visible"));
                Assert.That(css, Does.Contain("outline: 2px solid var(--colorStrokeFocus2)"));
            }
        }
    }
}
