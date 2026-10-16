# DASH-ADR-002: Fluent UI Blazor for the dashboard's components

- **Status:** Accepted
- **Date:** 2026-10-11
- **Source:** Chosen in the design discussion for Issue 1 (#92) from mockups of the Repositories page; recorded with task #94. The design is `docs/design/2026-10-11-solution-skeleton-and-host.md`, decisions 5 and 21

## Context

The dashboard's pages are grids, badges, message bars and, from the suppression Issue, dialogs. The Blazor Web App template styles its pages with Bootstrap and has no grid beyond `QuickGrid`, so anything past a plain table would be built and styled by hand. Its users are Blacklight's developers, who work in Azure DevOps, Microsoft 365 and Dynamics 365 every day.

Three styles were drawn as mockups of the same Repositories page, with rows from the local scan database: the template's Bootstrap with `QuickGrid`, Fluent UI Blazor, and MudBlazor.

## Decision

**Fluent UI Blazor** (`Microsoft.FluentUI.AspNetCore.Components`), Microsoft's open-source component library. It looks like Microsoft 365, Dynamics 365 and model-driven Power Apps, and has the data grid, badges, message bars and dialogs the later pages need. The app has no Bootstrap: the template was created with `--empty`, and the Bootstrap form rules left in its `app.css` were removed.

**Version 5.0.0**, the first stable v5, released on 25 September 2026. v4 still has patch releases (4.14.5 came out on 30 September), but new work is on v5, and a new app started on v4 would face a major upgrade later. v5 renamed some of v4's components: the app uses `FluentLayout` with `FluentLayoutItem` areas and `FluentNav` with `FluentNavItem`, and the home page's loading state (#96) uses `FluentSpinner`, v5's name for v4's `FluentProgressRing`. 5.0.0 worked under bUnit 2.11.3 in #94, so the fallback to 4.14.5 the design allowed for was not needed.

MudBlazor was turned down because its Material look does not match the Microsoft tools its users know; the template's Bootstrap because every component past a table would be hand-made.

## Consequences

One more package to keep up to date, copied into `Directory.Packages.props` and not kept in step with anything else (DASH-ADR-001). v5's documentation is at v5.fluentui-blazor.net; most examples found elsewhere are for v4 and use names v5 changed. Component tests register Fluent's services and answer its JavaScript calls loosely in bUnit, so they need no browser. The theme follows the browser's light or dark setting.

## Amendments

**2026-10-13 (#141, Issue 2 design):** the UI mockups in `docs/design/mockups/` name Fluent UI Blazor v4's components. In 5.0.0 the shell is `FluentLayout` with `FluentLayoutItem` areas, `FluentLayoutHamburger`, `FluentNav` and `FluentNavItem`; the spinner is `FluentSpinner`; and the theme is applied through `IThemeService` with `ThemeSettings`, not v4's `FluentDesignTheme`. The app is light only, with the accent `#9D2F84` applied exactly. Two departures from the mockups were agreed: at 1024 px or narrower the nav moves into v5's own drawer, opened by the hamburger, in place of the mockups' 48 px icon rail; and the nav lists only pages that exist, each later Issue adding its own link. Fluent's own focus ring is kept rather than the token sheet's accent ring, as the theme service does not set the focus token and Fluent's ring already meets contrast. v5 has no breadcrumb, search box or charts: a breadcrumb is built from `FluentLink`, a search box from `FluentTextInput`, and charts use Blazor-ApexCharts (DASH-ADR-003, #135). Icons come from the separate `Microsoft.FluentUI.AspNetCore.Components.Icons` 5.0.0 package. The header shows the mockups' 195 by 61 PNG logo until Blacklight supplies an SVG. The choice of Fluent UI Blazor is unchanged.

**2026-10-16 (#135, Issue 6 design):** the charts are drawn in Razor with no chart library, not with Blazor-ApexCharts as the 2026-10-13 amendment says (DASH-ADR-003). The choice of Fluent UI Blazor is unchanged.
