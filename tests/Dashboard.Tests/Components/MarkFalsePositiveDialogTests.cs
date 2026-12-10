using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Shared;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;
using static Dashboard.Tests.Components.MarkFalsePositiveDialogDriver;

namespace Dashboard.Tests.Components
{
    // MarkFalsePositive.dc.html: the dialog the pages host, opened as they open it. A required reason, a date that starts two
    // weeks ahead and can be cleared, and a Confirm that saves through IFindingTriage itself, so a failed save keeps the dialog
    // and the reason (Issue 5 design, decisions 39 to 41). Fluent's dialog is shown and hidden by its JavaScript, which bUnit
    // answers and records, and the browser's closing is played with its toggle events.
    [TestFixture]
    public class MarkFalsePositiveDialogTests
    {
        // Today is 15 Oct 2026 in UTC, so the date starts on 29 Oct and the earliest day is 16 Oct
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

        private const string Subtitle = "SQL built from strings · ProblemApp · Kudos Wall";

        private const string Reason = "Only runs against the test database";

        // How long a test waits for the dialog to answer its caller, which it does on the renderer's thread
        private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(5);

        // The mockup's title, the finding's name, repository and project, the Close button, the two fields with their labels,
        // placeholders and helpers, and the footer's two buttons, 480 px wide, and the dialog named for screen readers, as role
        // alertdialog must be (decision 39)
        [Test]
        public void Render_ShowsTheCopy()
        {
            using (BunitContext context = DialogContext(new FakeFindingTriage(), out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Open(context, host);

                IElement dialog = host.Find("fluent-dialog");
                IElement reason = host.Find("fluent-textarea");
                IElement date = host.Find(".fluent-datepicker fluent-text-input");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(host.Find("[slot='title'] h2")), Is.EqualTo("Mark false positive"));
                    Assert.That(TextOf(host.Find("[slot='title'] .subtitle")), Is.EqualTo(Subtitle));
                    Assert.That(CloseButton(host).GetAttribute("aria-label"), Is.EqualTo("Close"));
                    Assert.That(dialog.GetAttribute("style"), Does.Contain("width: 480px"));
                    Assert.That(dialog.GetAttribute("aria-label"), Is.EqualTo("Mark false positive"));
                    Assert.That(dialog.GetAttribute("type"), Is.EqualTo("alert"));
                    Assert.That(context.JSInterop.Invocations.Count(call => call.Identifier == ShowCall), Is.EqualTo(1));

                    Assert.That(TextOf(LabelOf(host, reason)), Is.EqualTo("Reason"));
                    Assert.That(reason.HasAttribute("required"), Is.True);
                    Assert.That(reason.GetAttribute("placeholder"), Is.EqualTo("Why is this not a real finding?"));
                    Assert.That(reason.GetAttribute("maxlength"), Is.EqualTo("1000"));
                    Assert.That(TextOf(MessageOf(reason)), Is.EqualTo("Required. Saved as the reason and shown in the finding's history."));

                    Assert.That(TextOf(LabelOf(host, date)), Is.EqualTo("Suppress until (optional)"));
                    Assert.That(date.GetAttribute("placeholder"), Is.EqualTo("Indefinitely"));
                    Assert.That(TextOf(MessageOf(date)), Is.EqualTo("Blank means indefinitely. With a date, the finding reopens on the first scan after it if it is still there."));

                    Assert.That(FooterButtons(host).Select(TextOf), Is.EqualTo(new[] { "Cancel", "Confirm" }));
                    Assert.That(FooterButtons(host)[0].GetAttribute("appearance"), Is.EqualTo("outline"));
                    Assert.That(FooterButtons(host)[1].GetAttribute("appearance"), Is.EqualTo("primary"));
                    Assert.That(host.FindAll("fluent-message-bar"), Is.Empty);
                }
            }
        }

        // Confirm waits for a reason with a character that is not a space, and goes back to disabled when the reason is cleared
        // or left as spaces only (decision 39)
        [Test]
        public void Confirm_DisabledUntilThereIsAReason()
        {
            using (BunitContext context = DialogContext(new FakeFindingTriage(), out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Open(context, host);

                bool disabledAtFirst = IsDisabled(Confirm(host));
                Type(host, "   ");
                bool disabledWithSpaces = IsDisabled(Confirm(host));
                Type(host, " \n\t ");
                bool disabledWithLineBreaks = IsDisabled(Confirm(host));
                Type(host, Reason);
                bool disabledWithAReason = IsDisabled(Confirm(host));
                Type(host, string.Empty);
                bool disabledWhenCleared = IsDisabled(Confirm(host));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(disabledAtFirst, Is.True);
                    Assert.That(disabledWithSpaces, Is.True);
                    Assert.That(disabledWithLineBreaks, Is.True);
                    Assert.That(disabledWithAReason, Is.False);
                    Assert.That(disabledWhenCleared, Is.True);
                }
            }
        }

        // The date starts 14 days from today in UTC, as RepoScanner ADR-019 says, and the calendar's earliest day is tomorrow:
        // today and before are disabled. Saved as the chosen day at 00:00 UTC (decisions 39 and 40).
        [Test]
        public async Task Date_StartsFourteenDaysAheadNoEarlierThanTomorrow()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                bool todayDisabled = host.Find("[aria-label='October 15']").HasAttribute("disabled");
                bool yesterdayDisabled = host.Find("[aria-label='October 14']").HasAttribute("disabled");
                bool tomorrowDisabled = host.Find("[aria-label='October 16']").HasAttribute("disabled");
                Type(host, Reason);
                Confirm(host).Click();
                await shown.WaitAsync(AnswerTimeout);

                DateTime? until = triage.Calls.Single().SuppressedUntilUtc;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(MarkFalsePositiveDialog.DefaultDays, Is.EqualTo(14));
                    Assert.That(todayDisabled, Is.True);
                    Assert.That(yesterdayDisabled, Is.True);
                    Assert.That(tomorrowDisabled, Is.False);
                    Assert.That(until, Is.EqualTo(new DateTime(2026, 10, 29, 0, 0, 0, DateTimeKind.Utc)));
                    Assert.That(until?.Kind, Is.EqualTo(DateTimeKind.Utc));
                }
            }
        }

        // A day picked in the calendar is saved as that day at 00:00 UTC, the moment the scanner's rule 6 counts from
        // (decision 40)
        [Test]
        public async Task Date_Picked_SavesThatDayAtMidnightUtc()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                host.Find("[aria-label='October 20']").Click();
                Type(host, Reason);
                Confirm(host).Click();
                await shown.WaitAsync(AnswerTimeout);

                DateTime? until = triage.Calls.Single().SuppressedUntilUtc;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(until, Is.EqualTo(new DateTime(2026, 10, 20, 0, 0, 0, DateTimeKind.Utc)));
                    Assert.That(until?.Kind, Is.EqualTo(DateTimeKind.Utc));
                }
            }
        }

        // Fluent's picker keeps its earliest day to the calendar: a day typed into the box before tomorrow is taken as typed. The
        // dialog takes it as tomorrow, the earliest it allows, so a false positive never starts out already expired (decision 39).
        [Test]
        public async Task Date_TypedBeforeTomorrow_SavesTomorrow()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                DateBox(host).Change("2026-10-01");
                Type(host, Reason);
                Confirm(host).Click();
                await shown.WaitAsync(AnswerTimeout);

                Assert.That(triage.Calls.Single().SuppressedUntilUtc, Is.EqualTo(new DateTime(2026, 10, 16, 0, 0, 0, DateTimeKind.Utc)));
            }
        }

        // A dialog left open across midnight UTC: the tomorrow it opened with is today by Confirm, and that day at 00:00 UTC has
        // passed, so the false positive would start out already expired. Confirm works tomorrow out again from the clock and
        // moves an earlier day to it, as it does a day typed before tomorrow (decision 39).
        [Test]
        public async Task Confirm_AfterMidnightUtc_SavesTheNewTomorrow()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);
                host.Find("[aria-label='October 16']").Click();
                Type(host, Reason);

                // From 12:00 on 15 October to one second past midnight
                context.Services.GetRequiredService<FakeTimeProvider>().Advance(TimeSpan.FromHours(12) + TimeSpan.FromSeconds(1));
                Confirm(host).Click();
                await shown.WaitAsync(AnswerTimeout);

                Assert.That(triage.Calls.Single().SuppressedUntilUtc, Is.EqualTo(new DateTime(2026, 10, 17, 0, 0, 0, DateTimeKind.Utc)));
            }
        }

        // A second day typed before tomorrow is moved to tomorrow too, and the box shows it, though the dialog's value is the same
        // as after the first: the box never shows a day other than the one that would be saved
        [Test]
        public void Date_TypedBeforeTomorrowTwice_ShowsTomorrowEachTime()
        {
            using (BunitContext context = DialogContext(new FakeFindingTriage(), out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Open(context, host);
                DateBox(host).Change("2026-10-20");
                string later = DateBox(host).GetAttribute("value") ?? string.Empty;

                DateBox(host).Change("2026-10-01");
                string first = DateBox(host).GetAttribute("value") ?? string.Empty;
                DateBox(host).Change("2026-10-02");
                string second = DateBox(host).GetAttribute("value") ?? string.Empty;

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(first, Is.Not.Empty);
                    Assert.That(first, Is.Not.EqualTo(later));
                    Assert.That(second, Is.EqualTo(first));
                }
            }
        }

        // Clearing the date is how "indefinitely" is chosen: the placeholder says so, and the save has no end date (decision 39)
        [Test]
        public async Task Date_Cleared_SavesIndefinitely()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                DateBox(host).Change(string.Empty);
                Type(host, Reason);
                Confirm(host).Click();
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(triage.Calls.Single().SuppressedUntilUtc, Is.Null);
                }
            }
        }

        // Cancel, the Close button and Escape each close the dialog as cancelled, with a reason typed and nothing saved
        // (decision 41). Escape is as the browser reports it: the dialog element closing, which Fluent hears as a toggle.
        [TestCase("Cancel")]
        [TestCase("Close")]
        [TestCase("Escape")]
        public async Task Cancel_SavesNothing(string how)
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);
                Type(host, Reason);

                Dismiss(host, how);
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.Null);
                    Assert.That(IsOpen(host), Is.False);
                    Assert.That(triage.Calls, Is.Empty);
                    // Cancel and Close hide the dialog; on Escape the browser has already closed it
                    Assert.That(HideCalls(context), Is.EqualTo(how == "Escape" ? 0 : 1));
                }
            }
        }

        // Confirm saves the finding the dialog was opened for, with the reason as typed, which the service trims, and closes with
        // Saved for the page to re-read and show its toast (decisions 40 and 41)
        [Test]
        public async Task Confirm_WhenSaved_ClosesWithSaved()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                Type(host, "  " + Reason + " ");
                Confirm(host).Click();
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(IsOpen(host), Is.False);
                    Assert.That(HideCalls(context), Is.EqualTo(1));
                    Assert.That(triage.Calls, Is.EqualTo(new[]
                    {
                        new TriageCall("MarkFalsePositiveAsync", 40, "  " + Reason + " ", new DateTime(2026, 10, 29, 0, 0, 0, DateTimeKind.Utc), null)
                    }));
                }
            }
        }

        // The finding changed before the save: the dialog closes with Changed, for the page to say so and show its latest state
        // (decision 41)
        [Test]
        public async Task Confirm_WhenChanged_ClosesWithChanged()
        {
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Changed };
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                Type(host, Reason);
                Confirm(host).Click();
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);

                Assert.That(outcome, Is.EqualTo(TriageOutcome.Changed));
            }
        }

        // A failed save keeps the dialog open with the error bar and the reason typed, so nothing is lost, and Confirm can be
        // pressed again (decision 41)
        [Test]
        public void Confirm_WhenFailed_StaysOpenWithTheBarAndTheReason()
        {
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Failed };
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                Type(host, Reason);
                Confirm(host).Click();
                host.WaitForState(() => host.FindAll("fluent-message-bar").Count == 1);

                IElement bar = host.Find("fluent-message-bar");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(shown.IsCompleted, Is.False);
                    Assert.That(IsOpen(host), Is.True);
                    Assert.That(HideCalls(context), Is.Zero);
                    Assert.That(TextOf(bar), Is.EqualTo("Can't save the change right now. The error is in the log."));
                    Assert.That(bar.GetAttribute("intent"), Is.EqualTo("error"));
                    Assert.That(host.Find("fluent-textarea").GetAttribute("value"), Is.EqualTo(Reason));
                    Assert.That(IsDisabled(Confirm(host)), Is.False);
                    Assert.That(triage.Calls, Has.Count.EqualTo(1));
                }
            }
        }

        // While the save runs, Confirm is disabled, so a second click saves nothing more; the first click's answer still closes
        // the dialog (Issue 5 plan, Review Focus 4, which Reopen's row button also meets)
        [Test]
        public async Task Confirm_WhileSaving_IsDisabledAndSavesOnce()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            TaskCompletionSource<TriageOutcome> hold = triage.Hold();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                Type(host, Reason);
                Confirm(host).Click();
                host.WaitForState(() => IsDisabled(Confirm(host)));
                Confirm(host).Click();
                bool disabledWhileSaving = IsDisabled(Confirm(host));
                hold.SetResult(TriageOutcome.Saved);
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(disabledWhileSaving, Is.True);
                    Assert.That(triage.Calls, Has.Count.EqualTo(1));
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                }
            }
        }

        // Escape while the save runs closes the dialog as cancelled and cancels the save, so nothing is saved after the person
        // chose not to (decisions 41 and 46)
        [Test]
        public async Task Escape_WhileSaving_CancelsTheSave()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            triage.Hold();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);

                Type(host, Reason);
                Confirm(host).Click();
                host.WaitForState(() => triage.Calls.Count == 1);
                Dismiss(host, "Escape");
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);
                host.WaitForState(() => triage.LastToken.IsCancellationRequested);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.Null);
                    Assert.That(triage.LastToken.IsCancellationRequested, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the dialog did threw");
                }
            }
        }

        // The date picker's calendar is a popover inside the dialog, whose toggle reaches the dialog's handler too: its closing is
        // not the dialog's, so the dialog stays open with the reason typed
        [Test]
        public void Toggle_OfThePickersCalendar_KeepsTheDialogOpen()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);
                Type(host, Reason);

                string popover = host.Find("fluent-dialog.mark-false-positive fluent-popover-b").Id!;
                Toggle(host, popover);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(shown.IsCompleted, Is.False);
                    Assert.That(IsOpen(host), Is.True);
                    Assert.That(IsDisabled(Confirm(host)), Is.False);
                }
            }
        }

        // The page keeps one dialog and opens it for each finding: every opening starts afresh, with this finding's subtitle, no
        // reason, the date two weeks from today by the clock then, and no bar from a failure before
        [Test]
        public async Task Show_Again_StartsAfresh()
        {
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Failed };
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> first = Open(context, host);
                Type(host, Reason);
                DateBox(host).Change("2026-11-20");
                Confirm(host).Click();
                host.WaitForState(() => host.FindAll("fluent-message-bar").Count == 1);
                Dismiss(host, "Cancel");
                await first.WaitAsync(AnswerTimeout);

                context.Services.GetRequiredService<FakeTimeProvider>().Advance(TimeSpan.FromDays(1));
                triage.Outcome = TriageOutcome.Saved;
                Task<TriageOutcome?> second = context.Renderer.Dispatcher.InvokeAsync(() => host.Instance.ShowAsync(41, "Private key · victim-repo · Kudos Wall · 36c582af"));
                host.WaitForState(() => IsOpen(host) && Subtitle(host).StartsWith("Private key", StringComparison.Ordinal));

                bool confirmDisabled = IsDisabled(Confirm(host));
                bool reasonEmpty = string.IsNullOrEmpty(host.Find("fluent-dialog.mark-false-positive fluent-textarea").GetAttribute("value"));
                int bars = host.FindAll("fluent-message-bar").Count;
                ConfirmWith(host, Reason);
                TriageOutcome? outcome = await second.WaitAsync(AnswerTimeout);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(confirmDisabled, Is.True);
                    Assert.That(reasonEmpty, Is.True);
                    Assert.That(bars, Is.Zero);
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
                    Assert.That(triage.Calls.Last(), Is.EqualTo(new TriageCall("MarkFalsePositiveAsync", 41, Reason, new DateTime(2026, 10, 30, 0, 0, 0, DateTimeKind.Utc), null)));
                }
            }
        }

        // The page closes with the dialog open: the page's wait ends as cancelled, and a save still running is cancelled
        [Test]
        public async Task Dispose_WhileOpen_AnswersCancelledAndCancelsTheSave()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            triage.Hold();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<MarkFalsePositiveDialog> host))
            {
                Task<TriageOutcome?> shown = Open(context, host);
                ConfirmWith(host, Reason);
                host.WaitForState(() => triage.Calls.Count == 1);

                await context.DisposeComponentsAsync();
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.Null);
                    Assert.That(triage.LastToken.IsCancellationRequested, Is.True);
                }
            }
        }

        // Fluent's context with the dialog's services, the triage the test holds and a clock at Now that only the test moves, and
        // the dialog drawn as a page draws it, closed
        private static BunitContext DialogContext(FakeFindingTriage triage, out IRenderedComponent<MarkFalsePositiveDialog> host)
        {
            BunitContext context = FluentTestContext.Create();
            FakeTimeProvider clock = new FakeTimeProvider(Now);
            context.Services.AddSingleton<IFindingTriage>(triage);
            context.Services.AddSingleton(clock);
            context.Services.AddSingleton<TimeProvider>(clock);
            FluentTestContext.UseInteractiveServer(context);
            host = context.Render<MarkFalsePositiveDialog>();
            return context;
        }

        // Opens the dialog for finding 40 as the pages do, on the renderer's thread, and waits until it is open. The task is the
        // dialog's answer.
        private static Task<TriageOutcome?> Open(BunitContext context, IRenderedComponent<MarkFalsePositiveDialog> host)
        {
            Task<TriageOutcome?> shown = context.Renderer.Dispatcher.InvokeAsync(() => host.Instance.ShowAsync(40, Subtitle));
            host.WaitForState(() => IsOpen(host));
            return shown;
        }

        // How many times the dialog was hidden through Fluent's JavaScript
        private static int HideCalls(BunitContext context)
        {
            return context.JSInterop.Invocations.Count(call => call.Identifier == HideCall);
        }

        // The date picker's box, which takes a typed day or nothing
        private static IElement DateBox(IRenderedComponent<MarkFalsePositiveDialog> host)
        {
            return host.Find(".fluent-datepicker fluent-text-input");
        }

        // The label Fluent's field draws for an input, by the input's id
        private static IElement LabelOf(IRenderedComponent<MarkFalsePositiveDialog> host, IElement input)
        {
            return host.Find($"label[for='{input.Id}']");
        }

        // The helper text Fluent's field draws under its input
        private static IElement MessageOf(IElement input)
        {
            return input.ParentElement!.QuerySelector("[slot='message']")!;
        }

        private static bool IsDisabled(IElement button)
        {
            return button.HasAttribute("disabled");
        }
    }
}
