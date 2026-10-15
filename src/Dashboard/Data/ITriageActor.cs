namespace Dashboard.Data
{
    // Whose name a triage change is saved under, in SuppressedBy and FindingEvents.Actor. A service, so tests give their own
    // name and the signed-in user's can replace the local account's once the dashboard is deployed with Easy Auth (#97)
    // (Issue 5 design, decision 2; DASH-ADR-004).
    public interface ITriageActor
    {
        string Name { get; }
    }
}
