using System;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Dashboard.Components.Shared
{
    // The three toasts the triage actions end in, and the Undo on two of them: what the Findings page and a finding's page each
    // would otherwise say in their own words and each do in their own way (Issue 5 design, decisions 45 and 47). Each page makes
    // one, with the afterUndo that shows what came of Undo on that page.
    //
    // Undo reopens the finding from the state the toast's action saved, with a token of its own and not the page's. The toast
    // outlives the page that showed it, and a person can click Undo after leaving, so it must still save then; only what Undo
    // draws is the page's business, and afterUndo is told the outcome whether the page is open or not, for the page to check
    // (decision 47; Issue 5 plan, Review Focus 5).
    public sealed class TriageToasts
    {
        // The action's label, which Fluent draws as a link in the toast
        internal const string UndoLabel = "Undo";

        private readonly INotificationService _notifications;
        private readonly IFindingTriage _triage;
        private readonly Func<int, TriageOutcome, Task> _afterUndo;

        public TriageToasts(INotificationService notifications, IFindingTriage triage, Func<int, TriageOutcome, Task> afterUndo)
        {
            _notifications = notifications;
            _triage = triage;
            _afterUndo = afterUndo;
        }

        // "Marked false positive" with the finding's name, and Undo, which reopens it from Suppressed
        public void MarkedFalsePositive(int findingId, string findingName)
        {
            // Not awaited: Fluent's toast completes only when it closes, and the page does not wait for it (Issue 3 design,
            // decision 27). Its lifetime is Fluent's own, 7 seconds, which pauses while the pointer is over it.
            _ = _notifications.ShowSuccessToastAsync("Marked false positive", $"{findingName}.", null, UndoLabel, UndoOnce(findingId, FindingState.Suppressed));
        }

        // "Marked resolved" with what the next scan does, and Undo, which reopens it from Resolved
        public void MarkedResolved(int findingId)
        {
            _ = _notifications.ShowSuccessToastAsync("Marked resolved", "The next scan reopens it if the code is still there.", null, UndoLabel, UndoOnce(findingId, FindingState.Resolved));
        }

        // "Reopened" with the finding's name and no action: Reopen is undone by marking the finding again (decision 45)
        public void Reopened(string findingName)
        {
            _ = _notifications.ShowSuccessToastAsync("Reopened", $"{findingName}.");
        }

        // The action of one toast, which saves once however many times Undo is clicked: Fluent closes the toast only when the
        // callback ends, so a second click can come in meanwhile, and a second Reopen would find the finding already Open and
        // show the Changed bar after the person's own success, as a second click on a button would (Issue 5 plan, Review Focus 4)
        private Func<ToastEventArgs, Task> UndoOnce(int findingId, FindingState savedState)
        {
            int clicked = 0;
            return _ => Interlocked.Exchange(ref clicked, 1) == 0 ? UndoAsync(findingId, savedState) : Task.CompletedTask;
        }

        // Fluent closes the toast when this ends. A save that fails or finds the finding changed is the page's to show, not
        // thrown: the service returns its outcome and logs it itself, page open or not (decision 46).
        private async Task UndoAsync(int findingId, FindingState savedState)
        {
            TriageOutcome outcome = await _triage.ReopenAsync(findingId, savedState, CancellationToken.None);
            await _afterUndo(findingId, outcome);
        }
    }
}
