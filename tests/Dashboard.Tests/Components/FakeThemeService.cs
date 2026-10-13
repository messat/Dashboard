using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Dashboard.Tests.Components
{
    // Stands in for Fluent's theme service, which talks to the browser: records each theme the app applies, and can
    // be told to fail. Every member the app does not use refuses, so a new call shows up as a failing test.
    internal sealed class FakeThemeService : IThemeService
    {
        public List<ThemeSettings> Applied { get; } = new List<ThemeSettings>();

        public Exception? Fail { get; set; }

        public Task SetThemeAsync(ThemeSettings settings)
        {
            if (Fail is not null)
            {
                return Task.FromException(Fail);
            }

            Applied.Add(settings);
            return Task.CompletedTask;
        }

        public Task ClearStoredThemeSettingsAsync()
        {
            throw new NotSupportedException();
        }

        public Task<Theme> CreateCustomThemeAsync(ThemeSettings settings)
        {
            throw new NotSupportedException();
        }

        public Task<string> GetBrandColorAsync()
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyDictionary<string, string>?> GetColorRampAsync()
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyDictionary<string, string>?> GetColorRampFromSettingsAsync(ThemeSettings settings)
        {
            throw new NotSupportedException();
        }

        public Task<ThemeSettings?> GetThemeSettingsAsync()
        {
            throw new NotSupportedException();
        }

        public Task<bool> IsDarkModeAsync()
        {
            throw new NotSupportedException();
        }

        public Task<bool> IsExactBrandColorAsync()
        {
            throw new NotSupportedException();
        }

        public Task<bool> IsSystemDarkAsync()
        {
            throw new NotSupportedException();
        }

        public Task SetThemeAsync(Theme theme)
        {
            throw new NotSupportedException();
        }

        public Task SetThemeAsync(ThemeColorVariant variant)
        {
            throw new NotSupportedException();
        }

        public Task SetThemeAsync(ThemeColorVariant variant, ThemeMode mode)
        {
            throw new NotSupportedException();
        }

        public Task SetThemeAsync(ThemeMode mode)
        {
            throw new NotSupportedException();
        }

        public Task SetThemeAsync(string color, bool isExact)
        {
            throw new NotSupportedException();
        }

        public Task SetThemeToElementAsync(ElementReference element, Theme theme)
        {
            throw new NotSupportedException();
        }

        public Task SetThemeToElementAsync(ElementReference element, ThemeSettings settings)
        {
            throw new NotSupportedException();
        }

        public Task SwitchDirectionAsync()
        {
            throw new NotSupportedException();
        }

        public Task<bool> SwitchThemeAsync()
        {
            throw new NotSupportedException();
        }
    }
}
