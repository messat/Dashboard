using System;
using Bunit;
using Dashboard.Components.Layout;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // Blacklight's accent through Fluent's theme service, light only (Issue 2 design, decisions 1, 5, 6 and 9)
    [TestFixture]
    public class BrandThemeTests
    {
        [Test]
        public void Render_FirstTime_AppliesTheBrandInLightModeExactly()
        {
            FakeThemeService theme = new FakeThemeService();
            using (BunitContext context = ThemeContext(theme, new FakeLogger<BrandTheme>()))
            {
                context.Render<BrandTheme>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(theme.Applied, Has.Count.EqualTo(1));
                    Assert.That(theme.Applied[0].Color, Is.EqualTo("#9D2F84"));
                    Assert.That(theme.Applied[0].Mode, Is.EqualTo(ThemeMode.Light));
                    Assert.That(theme.Applied[0].IsExact, Is.True);
                }
            }
        }

        [Test]
        public void Render_Again_DoesNotApplyItAgain()
        {
            FakeThemeService theme = new FakeThemeService();
            using (BunitContext context = ThemeContext(theme, new FakeLogger<BrandTheme>()))
            {
                IRenderedComponent<BrandTheme> brandTheme = context.Render<BrandTheme>();

                brandTheme.Render();

                Assert.That(theme.Applied, Has.Count.EqualTo(1));
            }
        }

        // A lost theme is cosmetic: one Warning, Fluent's default colours, and the page carries on (decision 9)
        [Test]
        public void Render_WhenTheThemeServiceFails_LogsOneWarningAndCarriesOn()
        {
            InvalidOperationException failure = new InvalidOperationException("no browser");
            FakeThemeService theme = new FakeThemeService { Fail = failure };
            FakeLogger<BrandTheme> logger = new FakeLogger<BrandTheme>();
            using (BunitContext context = ThemeContext(theme, logger))
            {
                Assert.DoesNotThrow(() => context.Render<BrandTheme>());

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(logger.Collector.Count, Is.EqualTo(1));
                    Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Warning));
                    Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not apply the Blacklight theme"));
                    Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                }
            }
        }

        // Fluent's context with the fake theme service in place of Fluent's own, and a logger the test can read
        private static BunitContext ThemeContext(FakeThemeService theme, FakeLogger<BrandTheme> logger)
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<IThemeService>(theme);
            context.Services.AddSingleton<ILogger<BrandTheme>>(logger);
            return context;
        }
    }
}
