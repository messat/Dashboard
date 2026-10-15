using System;

namespace Dashboard.Data
{
    // The name a change is saved under while there is no sign-in: the Windows account the dashboard runs under. This release
    // runs only on the developer's own machine, so that account is the person clicking. It must never be used in Azure, where
    // it would be App Service's process account, the same for every user; the signed-in user's name replaces it with Easy
    // Auth (#97) (Issue 5 design, decision 2; DASH-ADR-004). A singleton: the account does not change while the app runs.
    public sealed class LocalTriageActor : ITriageActor
    {
        public string Name
        {
            get
            {
                return Environment.UserName;
            }
        }
    }
}
