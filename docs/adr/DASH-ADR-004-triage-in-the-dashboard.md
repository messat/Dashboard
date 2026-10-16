# DASH-ADR-004: Triage in the dashboard: whose name is recorded, no second approver, and a conditional write

- **Status:** Accepted
- **Date:** 2026-10-15
- **Source:** Issue 5 design (`docs/design/2026-10-15-findings.md`), decisions 1 to 4; task #124

## Context

Issue 5 (#123) gives the dashboard its first writes to the scan database. On a finding's page, and from the Findings grid, a person can mark a false positive, mark a finding resolved, or reopen it.

[RepoScanner ADR-019](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-019-suppression-expires-by-default.md&version=GBdevelop) says a suppression is state on the `Finding` row, with a mandatory reason, and that the dashboard sets it. It leaves two questions open: who may suppress, and whether a permanent suppression needs a second approver.

There is no sign-in. The dashboard runs only on this machine in this release, and Entra sign-in through Easy Auth exists only on App Service, so it arrives with the deployment (DASH-ADR-001, #97). Yet `FindingEvents.Actor` is required, and RepoScanner ADR-019 gives a suppression a `SuppressedBy`, both up to 256 characters. Every change writes an event, so every change has to be saved with a name.

`Findings` has no concurrency column. RepoScanner's [data model design](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/design/2026-09-24-data-model-and-persistence.md&version=GBdevelop) chose none, because the scanner writes at 02:00 and the dashboard is used in the daytime. Scan now runs the scanner in the daytime, so a person and a scan can now change one finding at the same moment. A `rowversion` would need a RepoScanner migration, and the dashboard never changes the schema (DASH-ADR-001, [RepoScanner ADR-008](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-008-two-privilege-levels.md&version=GBdevelop)).

## Decision

**The name recorded is the Windows account the dashboard runs under.** It is `Environment.UserName`, written to `SuppressedBy` and to `FindingEvents.Actor`, and it comes through a small `ITriageActor` service so tests can give their own. This release runs only on localhost, on the developer's own machine, so the account running the dashboard is the person clicking. A fixed placeholder such as `dashboard` would record nothing useful. The scanner writes `scanner`, so the two never look alike. The local name must never be used in Azure, where it would be App Service's process account, the same for every user ([RepoScanner ADR-003](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/adr/ADR-003-app-service-linux-for-the-blazor-dashboard.md&version=GBdevelop)). Once the dashboard is deployed with Easy Auth (#97), the signed-in user's name replaces it.

**No second approver in this release.** Anyone can mark a false positive, and a reason is always needed. The "suppress until" date starts 14 days ahead, as RepoScanner ADR-019 says, and clearing it is a deliberate choice. With no sign-in, a second approver cannot be told apart from the first, and there are 5 to 10 users. This closes the question RepoScanner ADR-019 left open, for this release only.

**A dashboard change is a conditional write.** Each action is one `UPDATE` and one event `INSERT`, in one transaction. The `UPDATE` applies only while the finding is still in the state the page showed, checked in its `WHERE`:

- Mark false positive and Mark resolved apply only while the finding is Open. A false positive whose until date has passed counts as Open, as RepoScanner ADR-019's "not suppressed, or suppression expired" says.
- Reopen applies only while the finding is still Suppressed or Resolved.

When the `UPDATE` matches no row, nothing is saved, and the page says the finding changed and shows its latest state. The scanner is not changed and gets no concurrency column. The write needs no schema change and no more rights than `db_datawriter` gives `id-dashboard` (RepoScanner ADR-008).

## Consequences

A scan's own save window is not covered. It runs from loading a repository's findings to `SaveChanges`, well under a second, after the clone and the scan. A dashboard change made inside that window can be overwritten when the scan changes the same finding's `Status`:

- A finding marked false positive that the scan no longer finds ends Resolved (rule 3 of RepoScanner's [findings reconciliation design](https://dev.azure.com/Blacklight-Internal/Lumina/_git/RepoScanner?path=/docs/design/2026-09-27-findings-reconciliation.md&version=GBdevelop)).
- An expired false positive that is marked again ends Open (rule 6 of the same design).

Both events stay in the finding's history. A scan that only finds a finding again changes `LastSeenUtc` and `LineNumber` and never touches a dashboard change, as EF Core writes only the columns that changed. A concurrency column would close the window, but it needs a RepoScanner migration, and every RepoScanner migration stops the dashboard until its copy is checked (DASH-ADR-001).

The name is the Windows account, not a signed-in person. Whoever can reach the app can triage, and two people on one account would share a name. A finding's page shows that name in its history and in its state bar.

A false positive with no end date stays until someone reopens it, and nobody else has to agree to it. What stands in for approval is visibility. Every false positive keeps who, why and when in its event, is listed under the Suppressed status filter, says "No end date" on its page, and is undone with Reopen.

The decision is revisited with sign-in (#97). The signed-in user's name replaces the Windows account's then, and whether a permanent false positive needs a second approver is looked at again. This ADR is then amended with a dated note, or a new ADR says it replaces this one.

## Amendments

**2026-10-16 (#123):** two corrections from the review of Issue 5's branch. Mark resolved is on a finding's page only (Issue 5 design, decision 42), not on the Findings grid, whose rows have Mark false positive and Reopen; the Context's "on a finding's page, and from the Findings grid" holds for those two. And RepoScanner ADR-003 is cited in the Decision for the dashboard running on App Service in Azure, not for App Service's process account: that the Windows account's name would there be the process account's, the same for every user, is this ADR's own reasoning, not ADR-003's. The decision is otherwise unchanged.
