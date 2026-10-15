using System;
using System.Collections.Generic;
using System.Linq;

namespace Dashboard.Components.Shared
{
    // How the pages label a repository under its name: the project, and the start of the Azure DevOps ID when another
    // repository has the same name and project, as the local database's two victim-repo rows in Kudos Wall do. Moved out of
    // Repositories.razor for Scan activity to share (Issue 4 design, decision 4; Issue 3 design, decision 14).
    public static class RepositoryLabel
    {
        // The ids of the repositories that share their name and project with another, ignoring case. Worked out once per
        // list, not once per row, so a page asks it of the whole list it read.
        public static IReadOnlySet<int> Twins(IEnumerable<(int Id, string Name, string ProjectName)> repositories)
        {
            // Upper-cased invariantly, the case mapping that OrdinalIgnoreCase compares by, so a name and a project match
            // here as they did when each row was searched against the others
            return repositories
                .GroupBy(repository => (Name: repository.Name.ToUpperInvariant(), Project: repository.ProjectName.ToUpperInvariant()))
                .Where(group => group.Count() > 1)
                .SelectMany(group => group.Select(repository => repository.Id))
                .ToHashSet();
        }

        // The project, then " · " and the first 8 characters of the Azure DevOps ID for a twin: the ID is the only thing
        // that tells two such repositories apart
        public static string ProjectLine(string projectName, Guid azureDevOpsId, bool isTwin)
        {
            return isTwin ? $"{projectName} · {azureDevOpsId.ToString()[..8]}" : projectName;
        }
    }
}
