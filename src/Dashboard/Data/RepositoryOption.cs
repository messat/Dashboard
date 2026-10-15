using System;

namespace Dashboard.Data
{
    // One repository in the Scan activity page's select, whether or not it has runs, so the list matches Repositories'
    // (Issue 4 design, decisions 9 and 10). The Azure DevOps ID is there for the twin rule: two repositories with the same
    // name and project are told apart by its first 8 characters (decision 4).
    public sealed record RepositoryOption(int Id, Guid AzureDevOpsId, string ProjectName, string Name);
}
