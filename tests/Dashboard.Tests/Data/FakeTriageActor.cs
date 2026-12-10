using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Stands in for the Windows account's name, so a test knows the name every change is saved under (Issue 5 design,
    // decision 2)
    internal sealed class FakeTriageActor : ITriageActor
    {
        public const string TesterName = "tester";

        public string Name
        {
            get
            {
                return TesterName;
            }
        }
    }
}
