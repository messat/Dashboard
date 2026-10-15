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
    // MarkFalsePositive.dc.html: the dialog shown through Fluent's dialog service, as the pages show it, in Fluent's own dialog
    // provider. A required reason, a date that starts two weeks ahead and can be cleared, and a Confirm that saves through
    // IFindingTriage itself, so a failed save keeps the dialog and the reason (Issue 5 design, decisions 39 to 41).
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
        // placeholders and helpers, and the footer's two buttons, 480 px wide (decision 39)
        [Test]
        public void Render_ShowsTheCopy()
        {
            using (BunitContext context = DialogContext(new FakeFindingTriage(), out IRenderedComponent<FluentDialogProvider> provider))
            {
                Open(context, provider);

                IElement dialog = provider.Find("fluent-dialog");
                IElement reason = provider.Find("fluent-textarea");
                IElement date = provider.Find(".fluent-datepicker fluent-text-input");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(provider.Find("[slot='title'] h2")), Is.EqualTo("Mark false positive"));
                    Assert.That(TextOf(provider.Find("[slot='title'] .subtitle")), Is.EqualTo(Subtitle));
                    Assert.That(CloseButton(provider).GetAttribute("aria-label"), Is.EqualTo("Close"));
                    Assert.That(dialog.GetAttribute("style"), Does.Contain("width: 480px"));

                    Assert.That(TextOf(LabelOf(provider, reason)), Is.EqualTo("Reason"));
                    Assert.That(reason.HasAttribute("required"), Is.True);
                    Assert.That(reason.GetAttribute("placeholder"), Is.EqualTo("Why is this not a real finding?"));
                    Assert.That(reason.GetAttribute("maxlength"), Is.EqualTo("1000"));
                    Assert.That(TextOf(MessageOf(reason)), Is.EqualTo("Required. Saved as the reason and shown in the finding's history."));

                    Assert.That(TextOf(LabelOf(provider, date)), Is.EqualTo("Suppress until (optional)"));
                    Assert.That(date.GetAttribute("placeholder"), Is.EqualTo("Indefinitely"));
                    Assert.That(TextOf(MessageOf(date)), Is.EqualTo("Blank means indefinitely. With a date, the finding reopens on the first scan after it if it is still there."));

                    Assert.That(FooterButtons(provider).Select(TextOf), Is.EqualTo(new[] { "Cancel", "Confirm" }));
                    Assert.That(FooterButtons(provider)[0].GetAttribute("appearance"), Is.EqualTo("outline"));
                    Assert.That(FooterButtons(provider)[1].GetAttribute("appearance"), Is.EqualTo("primary"));
                    Assert.That(provider.FindAll("fluent-message-bar"), Is.Empty);
                }
            }
        }

        // Confirm waits for a reason with a character that is not a space, and goes back to disabled when the reason is cleared
        // or left as spaces only (decision 39)
        [Test]
        public void Confirm_DisabledUntilThereIsAReason()
        {
            using (BunitContext context = DialogContext(new FakeFindingTriage(), out IRenderedComponent<FluentDialogProvider> provider))
            {
                Open(context, provider);

                bool disabledAtFirst = IsDisabled(Confirm(provider));
                Type(provider, "   ");
                bool disabledWithSpaces = IsDisabled(Confirm(provider));
                Type(provider, " \n\t ");
                bool disabledWithLineBreaks = IsDisabled(Confirm(provider));
                Type(provider, Reason);
                bool disabledWithAReason = IsDisabled(Confirm(provider));
                Type(provider, string.Empty);
                bool disabledWhenCleared = IsDisabled(Confirm(provider));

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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                bool todayDisabled = provider.Find("[aria-label='October 15']").HasAttribute("disabled");
                bool yesterdayDisabled = provider.Find("[aria-label='October 14']").HasAttribute("disabled");
                bool tomorrowDisabled = provider.Find("[aria-label='October 16']").HasAttribute("disabled");
                Type(provider, Reason);
                Confirm(provider).Click();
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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                provider.Find("[aria-label='October 20']").Click();
                Type(provider, Reason);
                Confirm(provider).Click();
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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                DateBox(provider).Change("2026-10-01");
                Type(provider, Reason);
                Confirm(provider).Click();
                await shown.WaitAsync(AnswerTimeout);

                Assert.That(triage.Calls.Single().SuppressedUntilUtc, Is.EqualTo(new DateTime(2026, 10, 16, 0, 0, 0, DateTimeKind.Utc)));
            }
        }

        // A second day typed before tomorrow is moved to tomorrow too, and the box shows it, though the dialog's value is the same
        // as after the first: the box never shows a day other than the one that would be saved
        [Test]
        public void Date_TypedBeforeTomorrowTwice_ShowsTomorrowEachTime()
        {
            using (BunitContext context = DialogContext(new FakeFindingTriage(), out IRenderedComponent<FluentDialogProvider> provider))
            {
                Open(context, provider);
                DateBox(provider).Change("2026-10-20");
                string later = DateBox(provider).GetAttribute("value") ?? string.Empty;

                DateBox(provider).Change("2026-10-01");
                string first = DateBox(provider).GetAttribute("value") ?? string.Empty;
                DateBox(provider).Change("2026-10-02");
                string second = DateBox(provider).GetAttribute("value") ?? string.Empty;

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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                DateBox(provider).Change(string.Empty);
                Type(provider, Reason);
                Confirm(provider).Click();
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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);
                Type(provider, Reason);

                Dismiss(provider, how);
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);
                provider.WaitForState(() => provider.FindAll("fluent-dialog").Count == 0);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.Null);
                    Assert.That(triage.Calls, Is.Empty);
                }
            }
        }

        // Confirm saves the finding the dialog was opened for, with the reason as typed, which the service trims, and closes with
        // Saved for the page to re-read and show its toast (decisions 40 and 41)
        [Test]
        public async Task Confirm_WhenSaved_ClosesWithSaved()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                Type(provider, "  " + Reason + " ");
                Confirm(provider).Click();
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);
                provider.WaitForState(() => provider.FindAll("fluent-dialog").Count == 0);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(TriageOutcome.Saved));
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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                Type(provider, Reason);
                Confirm(provider).Click();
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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                Type(provider, Reason);
                Confirm(provider).Click();
                provider.WaitForState(() => provider.FindAll("fluent-message-bar").Count == 1);

                IElement bar = provider.Find("fluent-message-bar");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(shown.IsCompleted, Is.False);
                    Assert.That(provider.FindAll("fluent-dialog"), Has.Count.EqualTo(1));
                    Assert.That(TextOf(bar), Is.EqualTo("Can't save the change right now. The error is in the log."));
                    Assert.That(bar.GetAttribute("intent"), Is.EqualTo("error"));
                    Assert.That(provider.Find("fluent-textarea").GetAttribute("value"), Is.EqualTo(Reason));
                    Assert.That(IsDisabled(Confirm(provider)), Is.False);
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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                Type(provider, Reason);
                Confirm(provider).Click();
                provider.WaitForState(() => IsDisabled(Confirm(provider)));
                Confirm(provider).Click();
                bool disabledWhileSaving = IsDisabled(Confirm(provider));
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
            using (BunitContext context = DialogContext(triage, out IRenderedComponent<FluentDialogProvider> provider))
            {
                Task<TriageOutcome?> shown = Open(context, provider);

                Type(provider, Reason);
                Confirm(provider).Click();
                provider.WaitForState(() => triage.Calls.Count == 1);
                Dismiss(provider, "Escape");
                TriageOutcome? outcome = await shown.WaitAsync(AnswerTimeout);
                provider.WaitForState(() => triage.LastToken.IsCancellationRequested);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.Null);
                    Assert.That(triage.LastToken.IsCancellationRequested, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the dialog did threw");
                }
            }
        }

        // Fluent's context with the dialog's services: the triage the test holds and a clock at Now, then Fluent's own dialog
        // provider, which shows every dialog the service opens, as FluentProviders does in the app's layout
        private static BunitContext DialogContext(FakeFindingTriage triage, out IRenderedComponent<FluentDialogProvider> provider)
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<IFindingTriage>(triage);
            context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            FluentTestContext.UseInteractiveServer(context);
            provider = context.Render<FluentDialogProvider>();
            return context;
        }

        // Opens the dialog for finding 40 as the pages do, and waits until the provider shows it. The task is the dialog's answer.
        private static Task<TriageOutcome?> Open(BunitContext context, IRenderedComponent<FluentDialogProvider> provider)
        {
            IDialogService dialogs = context.Services.GetRequiredService<IDialogService>();
            Task<TriageOutcome?> shown = MarkFalsePositiveDialog.ShowAsync(dialogs, 40, Subtitle);
            provider.WaitForState(() => provider.FindAll("fluent-dialog").Count == 1);
            return shown;
        }

        // The date picker's box, which takes a typed day or nothing
        private static IElement DateBox(IRenderedComponent<FluentDialogProvider> provider)
        {
            return provider.Find(".fluent-datepicker fluent-text-input");
        }

        // The label Fluent's field draws for an input, by the input's id
        private static IElement LabelOf(IRenderedComponent<FluentDialogProvider> provider, IElement input)
        {
            return provider.Find($"label[for='{input.Id}']");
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
