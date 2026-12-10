using System;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // While there is no sign-in, a change is saved under the name of the Windows account the dashboard runs under: on the
    // developer's own machine, the person clicking (Issue 5 design, decision 2; DASH-ADR-004)
    [TestFixture]
    public class LocalTriageActorTests
    {
        [Test]
        public void Name_IsTheAccountName()
        {
            LocalTriageActor actor = new LocalTriageActor();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(actor.Name, Is.EqualTo(Environment.UserName));
                Assert.That(actor.Name, Is.Not.Empty);
            }
        }
    }
}
