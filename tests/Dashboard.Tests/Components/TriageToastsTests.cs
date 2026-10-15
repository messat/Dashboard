using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bunit;
using Dashboard.Components.Shared;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The three toasts the triage actions end in, and Undo (Issue 5 design, decisions 45 and 47): the words each toast has, the
    // Undo on two of them, and what Undo does, which the pages' own tests meet on each page. The last test shows Fluent's own
    // toast, which the pages' tests replace with a fake, running the callback when its link is clicked and closing.
    [TestFixture]
    public class TriageToastsTests
    {
        // Each toast as the design words it: Marked false positive and Marked resolved with an Undo action, Reopened with none
        [Test]
        public void Toasts_HaveTheirWordsAndTheirActions()
        {
            FakeNotificationService notifications = new FakeNotificationService();
            TriageToasts toasts = new TriageToasts(notifications, new FakeFindingTriage(), (_, _) => Task.FromResult(true));

            toasts.MarkedFalsePositive(40, "SQL built from strings");
            toasts.MarkedResolved(40, "SQL built from strings");
            toasts.Reopened("SQL built from strings");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(
                    notifications.Toasts.Select(toast => (toast.Title, toast.Message, toast.ActionLabel)),
                    Is.EqualTo(new (string, string?, string?)[]
                    {
                        ("Marked false positive", "SQL built from strings.", "Undo"),
                        ("Marked resolved", "The next scan reopens it if the code is still there.", "Undo"),
                        ("Reopened", "SQL built from strings.", null)
                    }));
                Assert.That(notifications.Toasts.Select(toast => toast.Action is null), Is.EqualTo(new[] { false, false, true }));
            }
        }

        // Undo reopens the finding of its own toast from the state that toast saved, with a token that nothing cancels, and tells
        // the page the outcome, whichever it is, for the page to show if it still can (decision 47)
        [TestCase(true, FindingState.Suppressed, TriageOutcome.Saved)]
        [TestCase(true, FindingState.Suppressed, TriageOutcome.Changed)]
        [TestCase(false, FindingState.Resolved, TriageOutcome.Saved)]
        [TestCase(false, FindingState.Resolved, TriageOutcome.Failed)]
        public async Task Undo_ReopensFromTheStateTheToastSaved_AndTellsThePage(bool falsePositive, FindingState saved, TriageOutcome outcome)
        {
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = outcome };
            List<(int FindingId, TriageOutcome Outcome)> told = new List<(int, TriageOutcome)>();
            TriageToasts toasts = new TriageToasts(notifications, triage, (findingId, result) =>
            {
                told.Add((findingId, result));
                return Task.FromResult(true);
            });
            if (falsePositive)
            {
                toasts.MarkedFalsePositive(41, "SQL built from strings");
            }
            else
            {
                toasts.MarkedResolved(41, "SQL built from strings");
            }

            await notifications.ClickActionAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(triage.Calls, Is.EqualTo(new[] { new TriageCall("ReopenAsync", 41, null, null, saved) }));
                Assert.That(triage.LastToken.CanBeCanceled, Is.False, "Its own token, which no page's closing cancels");
                Assert.That(told, Is.EqualTo(new[] { (41, outcome) }));
            }
        }

        // The page is told when Undo has finished, not before: the page's read must find the finding reopened
        [Test]
        public async Task Undo_TellsThePageOnlyOnceTheSaveHasEnded()
        {
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            TaskCompletionSource<TriageOutcome> save = triage.Hold();
            List<TriageOutcome> told = new List<TriageOutcome>();
            TriageToasts toasts = new TriageToasts(notifications, triage, (_, result) =>
            {
                told.Add(result);
                return Task.FromResult(true);
            });
            toasts.MarkedResolved(41, "SQL built from strings");

            Task undo = notifications.ClickActionAsync();
            bool toldWhileSaving = told.Count > 0;
            save.SetResult(TriageOutcome.Saved);
            await undo;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(toldWhileSaving, Is.False);
                Assert.That(told, Is.EqualTo(new[] { TriageOutcome.Saved }));
            }
        }

        // A link clicked twice before the toast has closed, as Fluent closes it only when the callback ends: one save, since a
        // second Reopen would find the finding already Open and the page would show the Changed bar after the person's own
        // success (Issue 5 plan, Review Focus 4)
        [TestCase(true)]
        [TestCase(false)]
        public async Task Undo_ClickedTwice_ReopensOnce(bool falsePositive)
        {
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            TaskCompletionSource<TriageOutcome> save = triage.Hold();
            List<TriageOutcome> told = new List<TriageOutcome>();
            TriageToasts toasts = new TriageToasts(notifications, triage, (_, result) =>
            {
                told.Add(result);
                return Task.FromResult(true);
            });
            if (falsePositive)
            {
                toasts.MarkedFalsePositive(41, "SQL built from strings");
            }
            else
            {
                toasts.MarkedResolved(41, "SQL built from strings");
            }

            Task first = notifications.ClickActionAsync();
            Task second = notifications.ClickActionAsync();
            save.SetResult(TriageOutcome.Saved);
            await Task.WhenAll(first, second);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(triage.Calls, Has.Count.EqualTo(1));
                Assert.That(told, Is.EqualTo(new[] { TriageOutcome.Saved }));
            }
        }

        // Undo's outcome when the page could not show it, having closed or moved on to another finding: Changed and Failed are
        // told in a toast of their own, through the notification service, which is the circuit's and outlives the page, with no
        // action (decision 47). The finding is named as its toast named it, for Marked resolved's too, whose words do not.
        [TestCase(true, TriageOutcome.Changed, ToastIntent.Warning, "SQL built from strings changed before the undo was saved, so nothing was saved.")]
        [TestCase(true, TriageOutcome.Failed, ToastIntent.Error, "Can't save the change right now. The error is in the log.")]
        [TestCase(false, TriageOutcome.Changed, ToastIntent.Warning, "Private key changed before the undo was saved, so nothing was saved.")]
        [TestCase(false, TriageOutcome.Failed, ToastIntent.Error, "Can't save the change right now. The error is in the log.")]
        public async Task Undo_NotShownByThePage_ShowsItsOutcomeInAToast(bool falsePositive, TriageOutcome outcome, ToastIntent intent, string message)
        {
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = outcome };
            TriageToasts toasts = new TriageToasts(notifications, triage, (_, _) => Task.FromResult(false));
            if (falsePositive)
            {
                toasts.MarkedFalsePositive(41, "SQL built from strings");
            }
            else
            {
                toasts.MarkedResolved(41, "Private key");
            }

            await notifications.ClickActionAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notifications.Toasts, Has.Count.EqualTo(2));
                Assert.That(notifications.Toasts.Last(), Is.EqualTo(new ShownToast(intent, "Undo not saved", message, null, null)));
            }
        }

        // Saved needs no word, whether the page showed it or not: the toast that held Undo closes as it ends, and the finding is
        // as it was before the action. Changed and Failed that the page showed are in its bar, so they need no toast either.
        [TestCase(TriageOutcome.Saved, false)]
        [TestCase(TriageOutcome.Saved, true)]
        [TestCase(TriageOutcome.Changed, true)]
        [TestCase(TriageOutcome.Failed, true)]
        public async Task Undo_SavedOrShownByThePage_ShowsNoToast(TriageOutcome outcome, bool shownByThePage)
        {
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = outcome };
            TriageToasts toasts = new TriageToasts(notifications, triage, (_, _) => Task.FromResult(shownByThePage));
            toasts.MarkedFalsePositive(41, "SQL built from strings");

            await notifications.ClickActionAsync();

            Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked false positive" }));
        }

        // Fluent's own toast, not the fake: the action is drawn as a link in the toast's action slot, labelled Undo, clicking it
        // runs the callback, and the toast closes once the callback has ended
        [Test]
        public void Undo_ClickedOnFluentsOwnToast_ReopensAndClosesIt()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                FluentTestContext.UseInteractiveServer(context);
                IRenderedComponent<FluentProviders> providers = context.Render<FluentProviders>();
                FakeFindingTriage triage = new FakeFindingTriage();
                List<(int FindingId, TriageOutcome Outcome)> told = new List<(int, TriageOutcome)>();
                TriageToasts toasts = new TriageToasts(context.Services.GetRequiredService<INotificationService>(), triage, (findingId, result) =>
                {
                    told.Add((findingId, result));
                    return Task.FromResult(true);
                });

                toasts.MarkedResolved(41, "SQL built from strings");
                providers.WaitForState(() => providers.FindAll("fluent-toast-b fluent-link[slot='action']").Count == 1);
                IReadOnlyList<string> beforeTheClick = providers.FindAll("fluent-toast-b").Select(toast => toast.GetAttribute("opened") ?? string.Empty).ToList();
                string label = providers.Find("fluent-toast-b fluent-link[slot='action']").TextContent;

                providers.Find("fluent-toast-b fluent-link[slot='action']").Click();
                providers.WaitForState(() => told.Count == 1 && providers.Find("fluent-toast-b").GetAttribute("opened") == "false");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(beforeTheClick, Is.EqualTo(new[] { "true" }));
                    Assert.That(label, Is.EqualTo("Undo"));
                    Assert.That(triage.Calls, Is.EqualTo(new[] { new TriageCall("ReopenAsync", 41, null, null, FindingState.Resolved) }));
                    Assert.That(told, Is.EqualTo(new[] { (41, TriageOutcome.Saved) }));
                }
            }
        }
    }
}
