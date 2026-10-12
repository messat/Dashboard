namespace Dashboard.Data
{
    // The schema the dashboard's copy of the model was written against (DASH-ADR-001)
    public static class ScanDatabaseSchema
    {
        // The newest of RepoScanner's migrations when this copy was last checked. When RepoScanner adds a migration, the
        // dashboard stops at start-up saying so: compare RepoScanner's new migration with the classes in this folder,
        // change any table or column the dashboard maps, then set this to the new migration's ID.
        public const string ExpectedMigration = "20260924190222_InitialCreate";
    }
}
