# Issue 2: App shell and theme (design)

- **Status:** Agreed in the design discussion, 2026-10-13
- **Date:** 2026-10-13
- **Work item:** Issue 2, #140 (tasks #141 to #145 and #139), under the epic Blazor Server dashboard (#85)
- **Branch:** `feature/140-app-shell-and-theme`
- **Visual spec:** `docs/design/mockups/` (`Shell.dc.html`, `Tokens.dc.html`, `Components.dc.html` and the notes in `canvas.json`), answering the brief in `docs/design/design-context.md`

## Purpose

Every page from Issue 3 on sits inside the shell the mockups draw. Issue 1 built a working app with Fluent's default layout: a blue header, one nav link and the repository count as the home page's content. This Issue replaces that frame with the mockups' shell and Blacklight's theme, once, before the first real page, so no page is styled twice.

```
+----------------------------------------------------------------------------------+
| [=] (shield) Code Repo Analysis          [Blacklight logo]                 ( )   |  AppHeader, 48 px, white
+----------------+-----------------------------------------------------------------+
| Home           |  Home                                                           |
|                |  How healthy your repositories are right now                    |  PageHeader
|                |  +-----------------------------------------------------------+  |
|  AppNav        |  | Open findings by severity, type and repository will show   |  |  the page, on the
|  240 px        |  | here.                                                      |  |  grey ground
|                |  +-----------------------------------------------------------+  |
+----------------+-----------------------------------------------------------------+
| Scan database: 6 repositories · Scan now sends to scan-ondemand                  |  StatusFooter, 32 px
+----------------------------------------------------------------------------------+
```

`[=]`, the hamburger, appears only at 1024 px wide or narrower, where the nav moves into Fluent's drawer. `( )` is the empty user slot for Easy Auth.

## Success criteria

From Issue 2 (#140):

1. The shell matches `Shell.dc.html` at 1440 px wide and holds at 1024 px.
2. The accent is `#9D2F84` through Fluent's theme, used only for the primary action, the selected nav item and links.
3. The footer strip shows the repository count and the queue on every page, and the home page no longer leads with them.
4. Every colour comes from Fluent's tokens or the app's own token variables, with no hex value in a component.

Criterion 1 is read with decisions 2 to 4: at 1024 px the nav moves into Fluent's drawer rather than becoming an icon rail, and it lists only the pages that exist. Criterion 2 is read with decision 10: the focus ring stays Fluent's own.

## Decisions

All agreed in the design discussion on 2026-10-13. Decisions 5, 9, 12 and 15 rest on the Fluent UI Blazor 5.0.0 package's own documentation, checked on 2026-10-13.

| # | Question | Decision | Reason |
|---|---|---|---|
| 1 | Light or dark | Light only. The theme is set to light mode whatever the browser prefers | The brief asks for it, and the token sheet was designed and contrast-checked on white only. A dark theme would need a second value and a second contrast check for every colour |
| 2 | Nav links to pages not built yet | The nav lists only pages that exist: Home in this Issue. Each later Issue adds its own link, with a test, in the same pull request as its page | No link leads to a dead end, and the nav always tells the truth |
| 3 | Collapsing the nav | Fluent v5's own: `FluentLayout` switches to its mobile layout at 1024 px or narrower, the nav moves into a drawer, and `FluentLayoutHamburger` in the header opens it. Above 1024 px the nav is 240 px and the hamburger is hidden | v5's hamburger is a drawer, not the mockup's 48 px icon rail. Using it means v5 handles the keyboard, focus and Escape, and there is no code of our own to keep. A departure from `Shell.dc.html`, recorded in DASH-ADR-002 |
| 4 | The Blacklight logo | The mockups' 195 by 61 PNG, copied to `wwwroot/images/blacklight-logo.png`, shown 30 px tall. An SVG replaces it when one is available | The mockups ship only the PNG. Swapping in an SVG later changes one file and no code |
| 5 | Applying the accent | `BrandTheme`, a component in the layout that renders nothing, calls `IThemeService.SetThemeAsync` on its first interactive render with `Brand.Accent`, set exact, in light mode. Fluent generates the hover and pressed shades | v5 applies themes from JavaScript and remembers them in the browser; there is no server-side setting. Chosen over overriding Fluent's colour variables in CSS, which Fluent's script writes over |
| 6 | Where the accent lives | `Brand.Accent = "#9D2F84"` in `src/Dashboard/Theme/Brand.cs`, the only place in the code that holds it. Styles use Fluent's brand tokens, such as `--colorBrandForeground1` | One value to change, and no component holds a hex |
| 7 | The app's own colours | `wwwroot/css/tokens.css` defines `--dash-` variables for the colours Fluent has no token for: severity, status and finding type, each from `Tokens.dc.html`. Neutrals, text, spacing and the type scale use Fluent's tokens directly | Fluent has no severity colours. Copying Fluent's own tokens would only drift |
| 8 | Keeping colours out of components | A test fails when any `.razor` or `.razor.css` file under `src/Dashboard/Components/` holds a hex colour. The template's `Layout/ReconnectModal.razor.css` is excluded by name, as generated code | Success criterion 4, checked on every test run rather than by eye |
| 9 | When a theme call fails | One Warning line, `Could not apply the Blacklight theme`, with the exception; the page keeps Fluent's default colours | A lost theme is cosmetic and must not end the circuit |
| 10 | The focus ring | Fluent's own, not the token sheet's accent ring | The theme service does not set the focus token, and Fluent's ring already meets contrast. Recorded in DASH-ADR-002 |
| 11 | The shell's structure | `MainLayout` arranges `BrandTheme`, `AppHeader`, `AppNav`, the page and `StatusFooter` in `FluentLayout`'s areas, then `FluentProviders` last. Each is its own component in `Components/Layout/`, with its own scoped CSS and tests | Small pieces that can each be read and tested alone |
| 12 | The header | 48 px, white (`--colorNeutralBackground1`), a 1 px divider below (`--colorNeutralStroke2`). Left: `FluentLayoutHamburger`, then the Shield icon (filled, 24 px, in `--colorBrandForeground1`) and "Code Repo Analysis", together one link to `/`. Centre: the logo, alt text "Blacklight Software", linking to `/`, positioned so the left and right groups never move it. Right: an empty 32 px user slot, hidden from screen readers | `Shell.dc.html`, element 1 and 2 |
| 13 | The nav | 240 px, white (`--colorNeutralBackground1`) with a 1 px divider on its right (`--colorNeutralStroke2`), `FluentNav` with one `FluentNavItem`: Home, `/`, matched exactly, with the Home icon, outlined at rest and filled when selected. Selected: the accent on icon and text, `--colorNeutralBackground1Selected` fill, a 3 px accent bar on the left, semibold | `Shell.dc.html`, element 3, with decision 2 |
| 14 | The footer | `StatusFooter`, 32 px, `--colorNeutralBackground3`, 12 px text in `--colorNeutralForeground3`. It takes over the count Issue 1 put on the home page: the same read through `IRepositoryQueries`, streamed while reading, persisted so a page view reads once, and read again on reload. Texts in The footer, below | The brief: the count is developer-facing and never the page's message |
| 15 | The page pattern | `PageHeader` in `Components/Shared/`: a required `Title`, an optional `Subtitle`, and optional `Filters` and `PrimaryAction` fragments. It renders the `<h1>`, the subtitle and, only when either fragment is given, the toolbar, filters left and primary action right, and sets the tab title to "{Title} · Code Repo Analysis". The page sits on the grey ground (`--colorNeutralBackground2`) with 24 by 32 px padding | `Shell.dc.html`, element 4. Every later page starts with it. `FocusOnNavigate` still finds the `<h1>` |
| 16 | The home page | `PageHeader` with "Home" and "How healthy your repositories are right now", then one `FluentCard`: "Open findings by severity, type and repository will show here." No database read of its own | The brief's first job for Home. Issue 6 fills the card's place with stat cards and charts |
| 17 | Icons | `Microsoft.FluentUI.AspNetCore.Components.Icons` 5.0.0: Shield and Home | v5 ships its icons as a separate package. Later pages add their own icons from it |
| 18 | What does not change | `Program`, the data model, the schema check, the settings and the queue | The shell is presentation only |
| 19 | New ADR | None. DASH-ADR-002 gains a dated amendment (#141): the mockups' v4 component names mapped to 5.0.0's, light only with the exact accent through `IThemeService`, the drawer instead of the icon rail, the nav listing only built pages, Fluent's focus ring, what v5 lacks (breadcrumb, search box, charts) and how each is met, the Icons package, and the PNG logo | The shell applies DASH-ADR-002's choice of library; it does not make a new one |
| 20 | Where this document lives | `docs/design/`, and the plan in `docs/superpowers/plans/` | As Issue 1 |

## Project layout

```
src/Dashboard/
  Theme/Brand.cs                               the accent's one hex value          #142
  Components/
    App.razor                                  + tokens.css link                    #142
    Layout/
      MainLayout.razor, .razor.css             arranges the shell                   #143, #144, #139
      BrandTheme.razor                         applies the theme, renders nothing   #142
      AppHeader.razor, .razor.css                                                   #143
      AppNav.razor, .razor.css                                                      #144
      StatusFooter.razor, .razor.css           the count and the queue             #139
    Shared/PageHeader.razor, .razor.css                                             #145
    Pages/Home.razor, .razor.css               PageHeader and the placeholder card  #145
    _Imports.razor                             + Icons alias                        #143
  wwwroot/
    css/tokens.css                             the app's own colour variables       #142
    images/blacklight-logo.png                 from the mockups                     #143
  Dashboard.csproj                             + Icons package                      #143

tests/Dashboard.Tests/
  Components/BrandThemeTests, FakeThemeService (test helper)                        #142
  Theme/TokensTests, ThemeRulesTests                                                #142
  Components/AppHeaderTests                                                         #143
  Components/AppNavTests                                                            #144
  Components/StatusFooterTests (Home's count tests move here)                       #139
  Components/PageHeaderTests, HomeTests                                             #145
  Components/MainLayoutTests, ProgramTests                                          updated as each piece lands

docs/adr/DASH-ADR-002-fluent-ui-blazor.md      dated amendment                      #141
Directory.Packages.props                       + Icons 5.0.0                        #143
README.md                                      the shell, the theme, the footer     #145
```

## The theme

`BrandTheme` injects `IThemeService` and, in `OnAfterRenderAsync` on the first render only, calls `SetThemeAsync` with a `ThemeSettings` of `Brand.Accent`, light mode and exact. It does nothing during prerendering, when there is no browser to talk to. Fluent remembers the theme in the browser's local storage, and its start-up script applies what it finds there before the circuit connects. Checked by hand in #145, against the local database with the browser set to dark: on a reload the accent and the light colours were there from the first paint, and the page stayed light. On a first visit there is nothing saved, so Fluent's own colours show until `BrandTheme` runs; locally the theme was saved within 170 ms of the load, too quickly to see, but over a slower connection it can show as a brief flash.

`tokens.css` is linked in `App.razor` after Fluent's stylesheet. Its variables, from `Tokens.dc.html`:

| Variable | Value | Text on it |
|---|---|---|
| `--dash-severity-critical` | `#962040` | `--dash-severity-critical-text`: `#FFFFFF` |
| `--dash-severity-high` | `#C74E0A` | `--dash-severity-high-text`: `#FFFFFF` |
| `--dash-severity-medium` | `#EAA300` | `--dash-severity-medium-text`: `#242424` |
| `--dash-severity-low` | `#4A6B80` | `--dash-severity-low-text`: `#FFFFFF` |
| `--dash-status-resolved` | `#107C10` | `--dash-status-resolved-text`: `#FFFFFF` |
| `--dash-status-completed` | `var(--dash-status-resolved)` | `var(--dash-status-resolved-text)` |
| `--dash-status-partially-completed` | `var(--dash-severity-medium)` | `var(--dash-severity-medium-text)` |
| `--dash-status-failed` | `var(--dash-severity-critical)` | `var(--dash-severity-critical-text)` |
| `--dash-type-secret` | `#A86B00` | |
| `--dash-type-package` | `#3B5BDB` | |
| `--dash-type-code-pattern` | `#0E8A6C` | |

Nothing displays them in this Issue; Issue 3's status badges are the first. Running uses Fluent's brand tokens, Open and Suppressed Fluent's neutrals, so they need no variable of their own.

## The footer

| State | Text |
|---|---|
| Reading | `Scan database: reading · Scan now sends to scan-ondemand` |
| Read | `Scan database: 6 repositories · Scan now sends to scan-ondemand`, with `1 repository` for one and `0 repositories` for none |
| Read failed | `Scan database: can't be read right now · Scan now sends to scan-ondemand`, and one Error line, `Could not read the scan database for the footer`, with the exception |

The queue's name comes from `QueueOptions.Name`; the queue is not contacted (Issue 1 design, decision 13). The read is Issue 1's, moved: `[StreamRendering]` sends the reading state at once, and `PersistentComponentState` hands the prerendered result to the interactive render, so a page view reads once and logs at most one Error line. The layout stays in place as the user moves between pages, so the footer reads once per visit, not per page. A reload reads again.

## Testing

Each task is written test first. `dotnet test` still needs no SQL Server, no Azurite and no network beyond `127.0.0.1`.

| Task | Tests |
|---|---|
| #141 | None: an ADR amendment |
| #142 | `BrandThemeTests`, with a fake `IThemeService`: the first render sends `#9D2F84`, exact, light, once; a later render sends nothing; a failing call logs one Warning and does not throw. `TokensTests`: `tokens.css` defines every variable in the table above with that value. `ThemeRulesTests`: no `.razor` or `.razor.css` file under `Components/`, but the excluded template file, holds a hex colour. `ProgramTests`: the served page links `css/tokens.css` |
| #143 | `AppHeaderTests`: "Code Repo Analysis" and the Shield icon in one link to `/`; the logo's source `images/blacklight-logo.png` and alt text, in a link to `/`; the user slot present, empty and hidden from screen readers; the hamburger present. `MainLayoutTests`: the header is in the layout |
| #144 | `AppNavTests`: exactly one link, Home to `/`; it is the active item on `/` |
| #139 | `StatusFooterTests`: every state in The footer, the singular and none, the persisted count and failure used without reading, an unfinished persisted read read again, the count saved when persisting, and a reload reading again (Issue 1's `HomeTests`, moved). `ProgramTests`: the served page holds `Scan database: 7 repositories · Scan now sends to scan-test`, and a slow read streams `Scan database: reading` before the count |
| #145 | `PageHeaderTests`: the `<h1>` and the subtitle; no toolbar when neither fragment is given; filters left and primary action right when they are; the tab title. `HomeTests`: the heading, the subtitle and the placeholder card, and no call to `IRepositoryQueries` |

By hand, in the Browser pane, after #145: at 1440 px against `Shell.dc.html`; at 1024 px, the nav in the drawer and the hamburger opening it; light with the pane set to dark; and the theme on a reload. What each showed goes in the pull request.

The 80% line coverage gate on `Dashboard` is run before the pull request is completed (RepoScanner ADR-029).

## Order of work

One task at a time, a commit each, whose message starts "This commit" and ends with its task number:

1. **#140** This design document, and the implementation plan.
2. **#141** DASH-ADR-002's amendment.
3. **#142** `Brand`, `BrandTheme`, `tokens.css` and the colour rule.
4. **#143** The Icons package, the logo and `AppHeader`.
5. **#144** `AppNav`.
6. **#139** `StatusFooter`, the count moving off the home page.
7. **#145** `PageHeader`, the home page's placeholder, the README, and the checks by hand.

## Not in Issue 2

| Item | Where it is on the board |
|---|---|
| Repositories, Scan activity, Findings and their nav links | Issues 3, 4 and 5 (#86, #131, #123) |
| Home's stat cards and charts | Issue 6 (#132) |
| The signed-in user in the header's slot | With Easy Auth (#97) |
| The mockup's 48 px icon rail | Not planned (decision 3) |
| A dark theme | Not planned (decision 1) |
| The SVG logo | When Blacklight supplies one (decision 4) |

## Known limitations

- On a browser's first visit, Fluent's default colours can show until the circuit connects and the theme is applied.
- The PNG logo is slightly soft on high-resolution screens until an SVG replaces it.
- The hamburger appears only at 1024 px or narrower; above that the nav is always open.
- Below 1024 px the layout is Fluent's mobile one; phones are out of scope, as the brief says.
