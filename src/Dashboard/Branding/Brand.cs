namespace Dashboard.Branding
{
    // Blacklight's brand in the dashboard (Issue 2 design, decision 6)
    public static class Brand
    {
        // The accent, from the token sheet (docs/design/mockups/Tokens.dc.html): the one place the code holds its hex.
        // BrandTheme hands it to Fluent's theme service, which generates the hover and pressed shades; styles use
        // Fluent's brand tokens, such as --colorBrandForeground1, never this value.
        public const string Accent = "#9D2F84";
    }
}
