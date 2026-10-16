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
    // (decision 47; Issue 5 plan, Review Focus 5). afterUndo answers whether the page showed the outcome. When it did not, as
    // when the page has closed or now shows another finding, an outcome that saved nothing is told in a toast of its own,
    // through the notification service, which is the circuit's and outlives the page (decision 47).
    public sealed class TriageToasts
    {
        // The action's label, which Fluent draws as a link in the toast
        internal const string UndoLabel = "Undo";

        // The title of the toast that says an Undo the page could not show saved nothing (decision 47)
        internal const string UndoNotSavedTitle = "Undo not saved";

        private readonly INotificationService _notifications;
        private readonly IFindingTriage _triage;
        private readonly Func<int, TriageOutcome, Task<bool>> _afterUndo;

        public TriageToasts(INotificationService notifications, IFindingTriage triage, Func<int, TriageOutcome, Task<bool>> afterUndo)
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
            _ = _notifications.ShowSuccessToastAsync("Marked false positive", $"{findingName}.", null, UndoLabel, UndoOnce(findingId, findingName, FindingState.Suppressed));
        }

        // "Marked resolved" with what the next scan does, and Undo, which reopens it from Resolved. The name is not in this
        // toast's words, only in the one that says its Undo saved nothing.
        public void MarkedResolved(int findingId, string findingName)
        {
            _ = _notifications.ShowSuccessToastAsync("Marked resolved", "The next scan reopens it if the code is still there.", null, UndoLabel, UndoOnce(findingId, findingName, FindingState.Resolved));
        }

        // "Reopened" with the finding's name and no action: Reopen is undone by marking the finding again (decision 45)
        public void Reopened(string findingName)
        {
            _ = _notifications.ShowSuccessToastAsync("Reopened", $"{findingName}.");
        }

        // The action of one toast, which saves once however many times Undo is clicked: Fluent closes the toast only when the
        // callback ends, so a second click can come in meanwhile, and a second Reopen would find the finding already Open and
        // show the Changed bar after the person's own success, as a second click on a button would (Issue 5 plan, Review Focus 4)
        private Func<ToastEventArgs, Task> UndoOnce(int findingId, string findingName, FindingState savedState)
        {
            int clicked = 0;
            return _ => Interlocked.Exchange(ref clicked, 1) == 0 ? UndoAsync(findingId, findingName, savedState) : Task.CompletedTask;
        }

        // Fluent closes the toast when this ends. A save that fails or finds the finding changed is shown, not thrown: the
        // service returns its outcome and logs it itself, page open or not (decision 46), and the page shows it in its bar
        // when it still can.
        private async Task UndoAsync(int findingId, string findingName, FindingState savedState)
        {
            TriageOutcome outcome = await _triage.ReopenAsync(findingId, savedState, CancellationToken.None);
            bool shown = await _afterUndo(findingId, outcome);
            if (!shown)
            {
                ShowUnseen(outcome, findingName);
            }
        }

        // An Undo whose page could not show what came of it, having closed or moved on to another finding. Saved needs no word:
        // the toast that held Undo closes, and the finding is as it was before the action. Changed and Failed would otherwise
        // be told to nobody, so each has a toast, with no action, in the words of the page's bars (decision 47). Not awaited,
        // as the other toasts are not.
        private void ShowUnseen(TriageOutcome outcome, string findingName)
        {
            switch (outcome)
            {
                case TriageOutcome.Changed:
                    _ = _notifications.ShowWarningToastAsync(UndoNotSavedTitle, $"{findingName} changed before the undo was saved, so nothing was saved.");
                    break;
                case TriageOutcome.Failed:
                    _ = _notifications.ShowErrorToastAsync(UndoNotSavedTitle, "Can't save the change right now. The error is in the log.");
                    break;
            }
        }
    }
}
