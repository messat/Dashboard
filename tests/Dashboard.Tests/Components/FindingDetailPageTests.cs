using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Dashboard.Components.Pages;
using Dashboard.Components.Shared;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // A finding's own page (#129): its states, its header, the state bar that says why it is in its state, the Where, What,
    // Evidence and History cards, the way back to the list, and the re-read every 10 seconds on a fake clock (Issue 5 design,
    // decisions 34 to 38, 42 to 47; Issue 5 plan, Review Focus 2, 4 and 5). The page is rendered by its Id parameter, as the
    // router gives it. The header's Mark false positive opens the Mark false positive dialog the page draws; Mark resolved and
    // Reopen save at once; and the toasts of the first two have an Undo.
    [TestFixture]
    public class FindingDetailPageTests
    {
        // One day after the sample finding's last scan, so it was last seen "1 d ago"
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

        private const string ReadFailedText = "Can't read the scan database right now. The error is in the log. Trying again every 10 seconds.";

        // The states
        // -----------------------------------------------------------------------------------------------------------------

        // FindingDetailLoading.dc.html: the breadcrumb already names the finding by its number, and a spinner says the
        // database is being read, marked busy (decision 38)
        [Test]
        public void Render_WhileReading_ShowsTheBreadcrumbAndSpinner()
        {
            TaskCompletionSource<FindingDetail?> read = new TaskCompletionSource<FindingDetail?>();
            using (BunitContext context = PageContext(new FakeFindingQueries().WithDetails(_ => read.Task), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = Open(context, 40);

                IElement crumbs = page.Find("nav[aria-label='Breadcrumb']");
                IElement loading = page.Find("section[aria-label='Loading']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(crumbs.QuerySelector("fluent-link")!), Is.EqualTo("Findings"));
                    Assert.That(crumbs.QuerySelector("fluent-link")!.GetAttribute("href"), Is.EqualTo("/findings"));
                    Assert.That(TextOf(crumbs.QuerySelector("[aria-current='page']")!), Is.EqualTo("Finding 40"));
                    Assert.That(loading.GetAttribute("aria-busy"), Is.EqualTo("true"));
                    Assert.That(loading.QuerySelector("fluent-spinner"), Is.Not.Null);
                    Assert.That(TextOf(loading), Is.EqualTo("Reading the scan database"));
                    Assert.That(page.FindAll("h1, .card, fluent-message-bar, fluent-badge"), Is.Empty);
                    Assert.That(TabTitle(context, page), Is.EqualTo("Finding 40 · Code Repo Analysis"));
                }

                read.SetResult(null);
            }
        }

        // FindingDetailNotFound.dc.html: the same breadcrumb, then what went wrong and the way out (decision 38)
        [Test]
        public void Render_ForAnUnknownId_SaysNotFound()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(null), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 9999);

                IElement notFound = page.Find("section[aria-label='Not found']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("nav[aria-label='Breadcrumb'] [aria-current='page']")), Is.EqualTo("Finding 9999"));
                    Assert.That(TextOf(notFound.QuerySelector("h1")!), Is.EqualTo("No finding with ID 9999"));
                    Assert.That(TextOf(notFound.QuerySelector("p")!), Is.EqualTo("The link may be wrong, or the finding is in a repository the scanner no longer tracks. Back to Findings"));
                    Assert.That(TextOf(notFound.QuerySelector("a")!), Is.EqualTo("Back to Findings"));
                    Assert.That(notFound.QuerySelector("a")!.GetAttribute("href"), Is.EqualTo("/findings"));
                    Assert.That(page.FindAll("section[aria-label='Loading'], .card, fluent-message-bar, fluent-spinner"), Is.Empty);
                    Assert.That(TabTitle(context, page), Is.EqualTo("Finding 9999 · Code Repo Analysis"));
                }
            }
        }

        // As the other pages (Issue 5 design, decision 33): the error is in the log once, whatever the number of tries, and the
        // page says so and keeps trying
        [Test]
        public void Render_WhenTheReadFails_ShowsTheErrorAndLogsOnce()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(_ => throw failure);
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<FindingDetailPage> logger, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => queries.GetCalls == 2);
                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => queries.GetCalls == 3);

                page.WaitForAssertion(() =>
                {
                    IReadOnlyList<FakeLogRecord> records = logger.Collector.GetSnapshot();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(page.FindAll("fluent-message-bar"), Has.Count.EqualTo(1));
                        Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(page.Find("fluent-message-bar").GetAttribute("intent"), Is.EqualTo("error"));
                        Assert.That(TextOf(page.Find("nav[aria-label='Breadcrumb'] [aria-current='page']")), Is.EqualTo("Finding 40"));
                        Assert.That(page.FindAll("h1, .card, fluent-spinner, section[aria-label='Not found']"), Is.Empty);
                        Assert.That(records, Has.Count.EqualTo(1));
                        Assert.That(records[0].Level, Is.EqualTo(LogLevel.Error));
                        Assert.That(records[0].Message, Is.EqualTo("Could not read finding 40 from the scan database"));
                        Assert.That(records[0].StructuredState!.Single(pair => pair.Key == "FindingId").Value, Is.EqualTo("40"));
                        Assert.That(records[0].Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        // Stale details with a clear warning beat a blank page, and one outage is one Error line and one Information line when
        // it reads again (decision 33)
        [Test]
        public void ReRead_WhenItFailsAndReadsAgain_KeepsTheFindingAndLogsEachOnce()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(detail),
                _ => throw new InvalidOperationException("The database went away"),
                _ => throw new InvalidOperationException("The database is still away"),
                _ => Task.FromResult<FindingDetail?>(detail));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<FindingDetailPage> logger, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                bool keptTheFinding = page.FindAll("h1").Count == 1 && page.FindAll(".card").Count == 4;
                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => queries.GetCalls == 3);
                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);

                page.WaitForAssertion(() =>
                {
                    IReadOnlyList<FakeLogRecord> records = logger.Collector.GetSnapshot();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(keptTheFinding, Is.True);
                        Assert.That(records.Select(record => record.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Information }));
                        Assert.That(records[0].Message, Is.EqualTo("Could not read finding 40 from the scan database"));
                        Assert.That(records[1].Message, Is.EqualTo("The finding page can read the scan database again"));
                        Assert.That(page.FindAll("h1"), Has.Count.EqualTo(1));
                    }
                });
            }
        }

        // The header
        // -----------------------------------------------------------------------------------------------------------------

        // FindingDetail.dc.html: the breadcrumb, then the severity badge, the name as the page's heading and the status badge,
        // then the type, the number and the two dates, each date with its UTC time in a tooltip (decision 34)
        [Test]
        public void Render_ShowsTheHeader()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4, Severity.Critical);
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement crumbs = page.Find("nav[aria-label='Breadcrumb']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(crumbs.QuerySelector("fluent-link")!), Is.EqualTo("Findings"));
                    Assert.That(crumbs.QuerySelector("fluent-link")!.GetAttribute("href"), Is.EqualTo("/findings"));
                    Assert.That(TextOf(crumbs.QuerySelector("[aria-current='page']")!), Is.EqualTo("SQL built from strings"));
                    Assert.That(page.FindAll("h1"), Has.Count.EqualTo(1));
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("SQL built from strings"));
                    Assert.That(TextOf(page.Find(".title-line .severity-badge fluent-badge")), Is.EqualTo("Critical"));
                    Assert.That(TextOf(page.Find(".title-line .finding-status fluent-badge")), Is.EqualTo("Open"));
                    Assert.That(page.FindAll(".meta .item").Select(TextOf), Is.EqualTo(new[] { "Code pattern", "Finding 40", "First seen 12 Oct", "Last seen 1 d ago" }));
                    Assert.That(TooltipOf(page, "finding-first-seen"), Is.EqualTo("2026-10-12 02:00 UTC"));
                    Assert.That(TooltipOf(page, "finding-last-seen"), Is.EqualTo("2026-10-14 02:00 UTC"));
                    Assert.That(page.FindAll(".header .actions"), Has.Count.EqualTo(1), "The place the header's buttons go");
                    Assert.That(TabTitle(context, page), Is.EqualTo("SQL built from strings · Code Repo Analysis"));
                }
            }
        }

        // FindingDetail.dc.html and FindingDetailSuppressed.dc.html: the header's buttons by state, on the right (decision 34). An
        // Open finding, an expired false positive among them since it counts as Open, has Mark false positive, the accent
        // button, the page's one primary action, and beside it Mark resolved, outline. A Suppressed or Resolved finding has
        // Reopen alone, in the accent, in place of the others.
        [TestCase("Open", "Mark false positive (primary), Mark resolved (outline)")]
        [TestCase("SuppressionExpired", "Mark false positive (primary), Mark resolved (outline)")]
        [TestCase("ReopenedByTheScanner", "Mark false positive (primary), Mark resolved (outline)")]
        [TestCase("SuppressedUntil", "Reopen (primary)")]
        [TestCase("SuppressedForGood", "Reopen (primary)")]
        [TestCase("ResolvedByAPerson", "Reopen (primary)")]
        [TestCase("ResolvedByTheScanner", "Reopen (primary)")]
        public void Header_ForEachState_HasItsActions(string state, string expected)
        {
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(DetailIn(state)), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Buttons(page), Is.EqualTo(expected));
                    Assert.That(page.FindAll(".header .actions fluent-button").Select(button => button.HasAttribute("disabled")), Has.All.False);
                }
            }
        }

        // The header's button opens the dialog for this finding, named with its repository and project line as the Where card
        // names them (decisions 34 and 39)
        [Test]
        public void Header_MarkFalsePositive_OpensTheDialogForThisFinding()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4)), triage, new FakeNotificationService()))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Mark false positive").Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
                string subtitle = MarkFalsePositiveDialogDriver.Subtitle(page);
                MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
                page.WaitForState(() => !MarkFalsePositiveDialogDriver.IsOpen(page));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(subtitle, Is.EqualTo("SQL built from strings · ProblemApp · Kudos Wall"));
                    Assert.That(triage.Calls.Select(call => call.FindingId), Is.EqualTo(new[] { 40 }));
                }
            }
        }

        // Saved: the page reads again at once, so the status badge, the state bar and the buttons change in place, and the toast
        // names the finding (decisions 41 and 47)
        [Test]
        public void Dialog_Saved_ReReadsAndShowsTheToast()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("SuppressedUntil")));
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, new FakeFindingTriage(), notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Mark false positive").Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
                MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
                page.WaitForState(() => queries.GetCalls == 2 && TextOf(page.Find(".title-line .finding-status fluent-badge")) == "Suppressed · until 12 Nov");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(MarkFalsePositiveDialogDriver.IsOpen(page), Is.False);
                    Assert.That(notifications.SuccessToasts, Is.EqualTo(new[] { "Marked false positive SQL built from strings." }));
                    Assert.That(Buttons(page), Is.EqualTo("Reopen (primary)"));
                    Assert.That(page.FindAll("fluent-message-bar[intent='warning']"), Is.Empty);
                }
            }
        }

        // The toast of a saved false positive has an Undo action as well as the finding's name (decision 47)
        [Test]
        public void MarkFalsePositive_Saved_ToastHasUndo()
        {
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4)), new FakeFindingTriage(), notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                MarkFalsePositiveFromTheHeader(page);
                page.WaitForState(() => notifications.Toasts.Count == 1);

                ShownToast toast = notifications.Toasts.Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(toast.Title, Is.EqualTo("Marked false positive"));
                    Assert.That(toast.Message, Is.EqualTo("SQL built from strings."));
                    Assert.That(toast.ActionLabel, Is.EqualTo("Undo"));
                }
            }
        }

        // Changed: nothing was saved, so there is no toast; the page reads again at once, shows the finding's latest state and
        // says why in a warning bar (decision 41)
        [Test]
        public void Dialog_Changed_ShowsTheChangedBar()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByTheScanner")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Changed };
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Mark false positive").Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
                MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
                page.WaitForState(() => queries.GetCalls == 2 && page.FindAll("fluent-message-bar[intent='warning']").Count == 1);

                IElement bar = page.Find("fluent-message-bar[intent='warning']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(bar), Is.EqualTo("This finding changed before your change was saved, so nothing was saved. It now shows its latest state."));
                    Assert.That(TextOf(page.Find(".title-line .finding-status fluent-badge")), Is.EqualTo("Resolved"));
                    Assert.That(notifications.SuccessToasts, Is.Empty);
                }
            }
        }

        // Mark resolved
        // -----------------------------------------------------------------------------------------------------------------

        // Mark resolved saves at once, with no dialog, and the page reads again so the badge, the state bar and the buttons change in
        // place. The toast says what the next scan does, with an Undo action (decisions 41, 42 and 47).
        [Test]
        public void MarkResolved_Saved_ShowsItsToastWithUndo()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && TextOf(page.Find(".title-line .finding-status fluent-badge")) == "Resolved");

                ShownToast toast = notifications.Toasts.Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls, Is.EqualTo(new[] { new TriageCall("MarkResolvedAsync", 40, null, null, null) }));
                    Assert.That(triage.LastToken.CanBeCanceled, Is.True, "The page's own token, so a page closed mid-save cancels it");
                    Assert.That(toast.Title, Is.EqualTo("Marked resolved"));
                    Assert.That(toast.Message, Is.EqualTo("The next scan reopens it if the code is still there."));
                    Assert.That(toast.ActionLabel, Is.EqualTo("Undo"));
                    Assert.That(Buttons(page), Is.EqualTo("Reopen (primary)"));
                    Assert.That(page.FindAll("fluent-message-bar[intent='warning'], fluent-message-bar[intent='error']"), Is.Empty);
                }
            }
        }

        // Changed: the finding was no longer Open, so nothing was saved and there is no toast; the page reads again at once and
        // says so in the warning bar, with the latest state (decisions 41 and 42)
        [Test]
        public void MarkResolved_Changed_ShowsTheChangedBar()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("SuppressedForGood")));
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, new FakeFindingTriage { Outcome = TriageOutcome.Changed }, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && page.FindAll("fluent-message-bar[intent='warning']").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar[intent='warning']")), Is.EqualTo("This finding changed before your change was saved, so nothing was saved. It now shows its latest state."));
                    Assert.That(TextOf(page.Find(".title-line .finding-status fluent-badge")), Is.EqualTo("Suppressed"));
                    Assert.That(notifications.Toasts, Is.Empty);
                }
            }
        }

        // Failed: nothing was saved, so there is no toast and no read; the page says so in an error bar, the buttons are enabled
        // again so the save can be tried again, and a save that is saved takes the bar away (decisions 41 and 46)
        [Test]
        public void MarkResolved_Failed_ShowsTheErrorBar()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(DetailIn("Open"));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Failed };
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar[intent='error']").Count == 1);

                IElement bar = page.Find("fluent-message-bar[intent='error']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(bar), Is.EqualTo("Can't save the change right now. The error is in the log."));
                    Assert.That(bar.QuerySelector("fluent-button"), Is.Null, "Only the grid's bar can be dismissed");
                    Assert.That(page.FindAll(".header .actions fluent-button").Select(button => button.HasAttribute("disabled")), Has.All.False);
                    Assert.That(notifications.Toasts, Is.Empty);
                    Assert.That(queries.GetCalls, Is.EqualTo(1), "Nothing changed, so nothing is read");
                }

                triage.Outcome = TriageOutcome.Saved;
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);
                Assert.That(notifications.Toasts, Has.Count.EqualTo(1));
            }
        }

        // Review Focus 4: a button clicked twice quickly. The second Mark resolved would find the finding already Resolved and
        // show the "changed" bar after the person's own success, so the header's buttons are disabled while the save runs, and
        // one save is made.
        [Test]
        public async Task MarkResolved_ClickedTwice_ResolvesOnce()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")));
            FakeFindingTriage triage = new FakeFindingTriage();
            TaskCompletionSource<TriageOutcome> firstSave = triage.Hold();
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => triage.Calls.Count == 1);
                IReadOnlyList<bool> disabledWhileSaving = page.FindAll(".header .actions fluent-button").Select(button => button.HasAttribute("disabled")).ToList();
                HeaderButton(page, "Mark resolved").Click();
                await AfterQueuedWorkAsync(context);
                int callsWhileSaving = triage.Calls.Count;

                firstSave.SetResult(TriageOutcome.Saved);
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(disabledWhileSaving, Is.EqualTo(new[] { true, true }));
                    Assert.That(callsWhileSaving, Is.EqualTo(1));
                    Assert.That(triage.Calls, Has.Count.EqualTo(1));
                    Assert.That(page.FindAll("fluent-message-bar[intent='warning'], fluent-message-bar[intent='error']"), Is.Empty, "No Changed bar after the person's own success");
                    Assert.That(notifications.Toasts, Has.Count.EqualTo(1));
                }
            }
        }

        // The page closes while Mark resolved saves: the save is given the page's own token and is cancelled with it, which is
        // neither a failed save nor a change, so the page shows nothing, reads nothing and throws nothing (decision 46)
        [Test]
        public async Task MarkResolved_WhenThePageClosesMidSave_CancelsTheSaveAndShowsNothing()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(DetailIn("Open"));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            triage.Hold();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => triage.Calls.Count == 1);

                await context.DisposeComponentsAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.LastToken.IsCancellationRequested, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(notifications.Toasts, Is.Empty);
                    Assert.That(queries.GetCalls, Is.EqualTo(1));
                }
            }
        }

        // Reopen
        // -----------------------------------------------------------------------------------------------------------------

        // Reopen saves at once, from the state the page shows, with no dialog, and the page reads again so the finding is Open
        // with Mark false positive and Mark resolved back. The toast names the finding and has no action: Reopen is undone by
        // marking the finding again (decisions 41, 43, 45 and 47).
        [TestCase("SuppressedUntil", FindingState.Suppressed)]
        [TestCase("SuppressedForGood", FindingState.Suppressed)]
        [TestCase("ResolvedByAPerson", FindingState.Resolved)]
        [TestCase("ResolvedByTheScanner", FindingState.Resolved)]
        public void Reopen_Saved_ShowsItsToast(string state, FindingState shown)
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn(state)),
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Reopen").Click();
                page.WaitForState(() => queries.GetCalls == 2 && TextOf(page.Find(".title-line .finding-status fluent-badge")) == "Open");

                ShownToast toast = notifications.Toasts.Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls, Is.EqualTo(new[] { new TriageCall("ReopenAsync", 40, null, null, shown) }));
                    Assert.That(triage.LastToken.CanBeCanceled, Is.True, "The page's own token, so a page closed mid-save cancels it");
                    Assert.That(toast.Title, Is.EqualTo("Reopened"));
                    Assert.That(toast.Message, Is.EqualTo("SQL built from strings."));
                    Assert.That(toast.ActionLabel, Is.Null);
                    Assert.That(toast.Action, Is.Null);
                    Assert.That(Buttons(page), Is.EqualTo("Mark false positive (primary), Mark resolved (outline)"));
                    Assert.That(page.FindAll("fluent-message-bar[intent='warning'], fluent-message-bar[intent='error']"), Is.Empty);
                }
            }
        }

        // Changed: the finding was not in the state the page showed, so nothing was saved and there is no toast; the page reads
        // again and says so in the warning bar, with the latest state (decisions 41 and 43)
        [Test]
        public void Reopen_Changed_ShowsTheChangedBar()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("SuppressedForGood")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByTheScanner")));
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, new FakeFindingTriage { Outcome = TriageOutcome.Changed }, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Reopen").Click();
                page.WaitForState(() => queries.GetCalls == 2 && page.FindAll("fluent-message-bar[intent='warning']").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find(".title-line .finding-status fluent-badge")), Is.EqualTo("Resolved"));
                    Assert.That(notifications.Toasts, Is.Empty);
                }
            }
        }

        // Failed: as Mark resolved, an error bar, no toast and no read (decisions 41 and 46)
        [Test]
        public void Reopen_Failed_ShowsTheErrorBar()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(DetailIn("SuppressedForGood"));
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, new FakeFindingTriage { Outcome = TriageOutcome.Failed }, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                HeaderButton(page, "Reopen").Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar[intent='error']").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar[intent='error']")), Is.EqualTo("Can't save the change right now. The error is in the log."));
                    Assert.That(Buttons(page), Is.EqualTo("Reopen (primary)"));
                    Assert.That(notifications.Toasts, Is.Empty);
                    Assert.That(queries.GetCalls, Is.EqualTo(1));
                }
            }
        }

        // Undo
        // -----------------------------------------------------------------------------------------------------------------

        // Undo reopens the finding from the state just saved, with a token of its own, and the page reads again so the finding
        // is Open once more, with no toast of its own and no bar (decision 47)
        [TestCase("MarkFalsePositive", "SuppressedUntil", FindingState.Suppressed)]
        [TestCase("MarkResolved", "ResolvedByAPerson", FindingState.Resolved)]
        public async Task Undo_ReopensFromTheStateJustSaved(string action, string savedState, FindingState saved)
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn(savedState)),
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                Act(page, action);
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");

                await notifications.ClickActionAsync();
                page.WaitForState(() => queries.GetCalls == 3 && TextOf(page.Find(".title-line .finding-status fluent-badge")) == "Open");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls.Select(call => (call.Method, call.FindingId, call.State)), Is.EqualTo(new (string, int, FindingState?)[]
                    {
                        (action == "MarkResolved" ? "MarkResolvedAsync" : "MarkFalsePositiveAsync", 40, null),
                        ("ReopenAsync", 40, saved)
                    }));
                    Assert.That(triage.LastToken.CanBeCanceled, Is.False, "Its own token, not the page's");
                    Assert.That(notifications.Toasts, Has.Count.EqualTo(1));
                    Assert.That(Buttons(page), Is.EqualTo("Mark false positive (primary), Mark resolved (outline)"));
                    Assert.That(page.FindAll("fluent-message-bar[intent='warning'], fluent-message-bar[intent='error']"), Is.Empty);
                }
            }
        }

        // Undo after something else changed the finding: nothing is saved, and the page says so in the Changed bar and shows the
        // latest state, with no toast, which is only for a page that has gone (decisions 41 and 47)
        [Test]
        public async Task Undo_AfterTheFindingChanged_ShowsTheChangedBar()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("SuppressedForGood")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");
                triage.Outcome = TriageOutcome.Changed;

                await notifications.ClickActionAsync();
                page.WaitForState(() => queries.GetCalls == 3 && page.FindAll("fluent-message-bar[intent='warning']").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar[intent='warning']")), Does.StartWith("This finding changed before your change was saved"));
                    Assert.That(TextOf(page.Find(".title-line .finding-status fluent-badge")), Is.EqualTo("Suppressed"));
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked resolved" }));
                }
            }
        }

        // Undo when the save fails: the page shows the Failed bar, with no toast, and nothing is read since nothing changed
        // (decisions 46 and 47)
        [Test]
        public async Task Undo_Failed_ShowsTheErrorBar()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");
                triage.Outcome = TriageOutcome.Failed;

                await notifications.ClickActionAsync();
                page.WaitForState(() => page.FindAll("fluent-message-bar[intent='error']").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar[intent='error']")), Is.EqualTo("Can't save the change right now. The error is in the log."));
                    Assert.That(queries.GetCalls, Is.EqualTo(2));
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked resolved" }));
                }
            }
        }

        // Review Focus 5: the toast outlives the page. Undo clicked after leaving still reopens the finding, with its own token
        // and not the closed page's, which is cancelled, and touches nothing of the closed page: a closed page that was told
        // would read again to show the outcome, and it reads nothing (decision 47)
        [Test]
        public async Task Undo_AfterThePageClosed_StillReopens()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");
                CancellationToken pagesToken = triage.LastToken;
                await context.DisposeComponentsAsync();
                triage.Outcome = TriageOutcome.Changed;

                await notifications.ClickActionAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls.Last(), Is.EqualTo(new TriageCall("ReopenAsync", 40, null, null, FindingState.Resolved)));
                    Assert.That(pagesToken.IsCancellationRequested, Is.True, "The page's token is cancelled by its closing");
                    Assert.That(triage.LastToken.CanBeCanceled, Is.False, "Undo's own token, which the closing cannot cancel");
                    Assert.That(queries.GetCalls, Is.EqualTo(2), "The closed page reads again for nothing, and so shows no Changed bar");
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                }
            }
        }

        // Undo clicked after leaving the page, when the save is not saved: the closed page has no bar to show it in, so the
        // outcome is told in a toast of its own, a warning for Changed and an error for Failed, with no action, through the
        // circuit's notification service, which outlives the page (decision 47)
        [TestCase(TriageOutcome.Changed, ToastIntent.Warning, "SQL built from strings changed before the undo was saved, so nothing was saved.")]
        [TestCase(TriageOutcome.Failed, ToastIntent.Error, "Can't save the change right now. The error is in the log.")]
        public async Task Undo_NotSavedAfterThePageClosed_ShowsItsOutcomeInAToast(TriageOutcome outcome, ToastIntent intent, string message)
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");
                await context.DisposeComponentsAsync();
                triage.Outcome = outcome;

                await notifications.ClickActionAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked resolved", "Undo not saved" }));
                    Assert.That(notifications.Toasts.Last(), Is.EqualTo(new ShownToast(intent, "Undo not saved", message, null, null)));
                    Assert.That(queries.GetCalls, Is.EqualTo(2), "The closed page reads nothing");
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                }
            }
        }

        // Undo saved after leaving the page needs no word: the toast that held it closes, and the finding is as it was before
        [Test]
        public async Task Undo_SavedAfterThePageClosed_ShowsNoToast()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");
                await context.DisposeComponentsAsync();

                await notifications.ClickActionAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls.Last(), Is.EqualTo(new TriageCall("ReopenAsync", 40, null, null, FindingState.Resolved)));
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked resolved" }));
                }
            }
        }

        // Back or Forward to another finding between the save and Undo: Undo still reopens the first finding, but its outcome
        // is no news on the page that now shows another one, which reads nothing and draws no bar for it. The page did not show
        // that nothing was saved, so a toast of its own says so, naming the first finding (decision 47).
        [Test]
        public async Task Undo_AfterAnotherFindingIsShown_DrawsNothingAndTellsItInAToast()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(DetailIn("Open")),
                _ => Task.FromResult<FindingDetail?>(DetailIn("ResolvedByAPerson")),
                _ => Task.FromResult<FindingDetail?>(SampleFindings.Detail(41, 4)));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                HeaderButton(page, "Mark resolved").Click();
                page.WaitForState(() => queries.GetCalls == 2 && Buttons(page) == "Reopen (primary)");
                page.Render(parameters => parameters.Add(component => component.Id, 41));
                page.WaitForState(() => queries.GetCalls == 3 && page.FindAll("h1").Count == 1);
                triage.Outcome = TriageOutcome.Changed;

                await notifications.ClickActionAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls.Last(), Is.EqualTo(new TriageCall("ReopenAsync", 40, null, null, FindingState.Resolved)));
                    Assert.That(queries.GetIds, Is.EqualTo(new[] { 40, 40, 41 }));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                    Assert.That(TextOf(page.Find("nav[aria-label='Breadcrumb'] [aria-current='page']")), Is.EqualTo("SQL built from strings"));
                    Assert.That(page.FindAll(".meta .item").Select(TextOf), Does.Contain("Finding 41"));
                    Assert.That(notifications.Toasts.Last(), Is.EqualTo(new ShownToast(ToastIntent.Warning, "Undo not saved", "SQL built from strings changed before the undo was saved, so nothing was saved.", null, null)));
                }
            }
        }

        // A package is named by its package, version and advisory, the part after the dot muted, in the heading, the breadcrumb
        // and the tab (decision 14)
        [Test]
        public void Render_ForAPackage_NamesItByPackageVersionAndAdvisory()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4) with
            {
                ScannerType = ScannerType.Package,
                RuleId = "PKG001",
                PackageName = "System.Text.Json",
                PackageVersion = "8.0.3",
                AdvisoryUrl = "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w"
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                const string name = "System.Text.Json 8.0.3 · GHSA-hh2w-p6rv-4g7w";
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo(name));
                    Assert.That(TextOf(page.Find("h1 .detail")), Is.EqualTo("· GHSA-hh2w-p6rv-4g7w"));
                    Assert.That(TextOf(page.Find("nav[aria-label='Breadcrumb'] [aria-current='page']")), Is.EqualTo(name));
                    Assert.That(page.FindAll(".meta .item").Select(TextOf).First(), Is.EqualTo("Package"));
                    Assert.That(TabTitle(context, page), Is.EqualTo(name + " · Code Repo Analysis"));
                }
            }
        }

        // Each type's label in the second line, as the grid names them
        [TestCase(ScannerType.Secret, "Secret")]
        [TestCase(ScannerType.Package, "Package")]
        [TestCase(ScannerType.CodePattern, "Code pattern")]
        public void Render_ShowsTheTypeBesideItsIcon(ScannerType type, string label)
        {
            FindingDetail detail = SampleFindings.Detail(40, 4) with { ScannerType = type };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement item = page.FindAll(".meta .item").First();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(item), Is.EqualTo(label));
                    Assert.That(item.QuerySelector("svg"), Is.Not.Null);
                }
            }
        }

        // The state bar
        // -----------------------------------------------------------------------------------------------------------------

        // An info bar under the header that says why the finding is in its state, in decision 36's words, with the status badge
        // beside the name; an Open finding has none. The false positive was marked on 12 Oct by alice with its reason, and the
        // finding was resolved on 14 Oct.
        [TestCase("SuppressedUntil", "Marked false positive by alice on 12 Oct: Test fixture, not one of ours. Until 12 Nov. The first scan after that reopens it if it is still there.", "Suppressed · until 12 Nov")]
        [TestCase("SuppressedForGood", "Marked false positive by alice on 12 Oct: Test fixture, not one of ours. No end date: it stays a false positive until someone reopens it.", "Suppressed")]
        [TestCase("SuppressionExpired", "Marked false positive by alice until 10 Oct, which has passed, so it counts as open. The next scan marks it Open.", "Open")]
        [TestCase("ResolvedByAPerson", "Marked resolved by alice on 14 Oct. The next scan reopens it if the code is still there.", "Resolved")]
        [TestCase("ResolvedByTheScanner", "Resolved: the scan on 14 Oct no longer found it.", "Resolved")]
        [TestCase("Open", null, "Open")]
        [TestCase("ReopenedByTheScanner", null, "Open")]
        public void Render_StateBar_ForEachState(string state, string? expectedBar, string expectedBadge)
        {
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(DetailIn(state)), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IReadOnlyList<IElement> bars = page.FindAll("[role='status']").ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find(".title-line .finding-status fluent-badge")), Is.EqualTo(expectedBadge));
                    if (expectedBar is null)
                    {
                        Assert.That(bars, Is.Empty);
                    }
                    else
                    {
                        Assert.That(bars, Has.Count.EqualTo(1));
                        Assert.That(bars[0].TagName, Is.EqualTo("FLUENT-MESSAGE-BAR"));
                        Assert.That(bars[0].GetAttribute("intent"), Is.EqualTo("info"));
                        Assert.That(TextOf(bars[0]), Is.EqualTo(expectedBar));
                        // Not dismissible: it says why the finding is as it is, and goes when that stops being true
                        Assert.That(bars[0].QuerySelector("[slot='dismiss'], .dismiss, fluent-button"), Is.Null);
                    }
                }
            }
        }

        // The bar sits between the header and the cards (decision 36)
        [Test]
        public void Render_StateBar_SitsUnderTheHeaderAndAboveTheCards()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(DetailIn("SuppressedUntil")), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement header = page.Find(".header");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(header.NextElementSibling?.GetAttribute("role"), Is.EqualTo("status"));
                    Assert.That(header.NextElementSibling?.NextElementSibling?.ClassName, Does.Contain("body"));
                }
            }
        }

        // A finding marked false positive more than once, and reopened between, says who marked it last and when: the newest
        // Suppressed event, not the first (decision 36)
        [Test]
        public void Render_StateBar_Suppressed_UsesTheNewestSuppressedEvent()
        {
            FindingDetail detail = DetailIn("SuppressedForGood") with
            {
                SuppressedBy = "bob",
                Events = new[]
                {
                    SampleFindings.Event(5, FindingEventType.Suppressed, new DateTime(2026, 10, 14, 8, 0, 0), "bob", "Second look"),
                    SampleFindings.Event(4, FindingEventType.Reopened, new DateTime(2026, 10, 13, 8, 0, 0), "carol"),
                    SampleFindings.Event(3, FindingEventType.Suppressed, new DateTime(2026, 10, 12, 8, 0, 0), "alice", "First look"),
                    SampleFindings.Event(1, FindingEventType.Detected, new DateTime(2026, 10, 10, 2, 0, 0))
                },
                SuppressionReason = "Second look"
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                Assert.That(TextOf(page.Find("[role='status']")), Does.StartWith("Marked false positive by bob on 14 Oct: Second look"));
            }
        }

        // Resolved again by someone else after the scanner reopened it: the newest Resolved event says who (decision 36)
        [Test]
        public void Render_StateBar_Resolved_UsesTheNewestResolvedEvent()
        {
            FindingDetail detail = DetailIn("ResolvedByTheScanner") with
            {
                Events = new[]
                {
                    SampleFindings.Event(6, FindingEventType.Resolved, new DateTime(2026, 10, 14, 9, 15, 0), "alice"),
                    SampleFindings.Event(5, FindingEventType.Reopened, new DateTime(2026, 10, 13, 2, 0, 0)),
                    SampleFindings.Event(4, FindingEventType.Resolved, new DateTime(2026, 10, 12, 2, 0, 0)),
                    SampleFindings.Event(1, FindingEventType.Detected, new DateTime(2026, 10, 10, 2, 0, 0))
                }
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                Assert.That(TextOf(page.Find("[role='status']")), Is.EqualTo("Marked resolved by alice on 14 Oct. The next scan reopens it if the code is still there."));
            }
        }

        // A finding whose event is missing, such as one changed in the database by hand, still says what the row holds: who
        // marked it from SuppressedBy, and when it was resolved from ResolvedUtc (decision 36)
        [TestCase("SuppressedUntil", "Marked false positive by alice: Test fixture, not one of ours. Until 12 Nov. The first scan after that reopens it if it is still there.")]
        [TestCase("ResolvedByTheScanner", "Resolved: the scan on 14 Oct no longer found it.")]
        public void Render_StateBar_WithoutItsEvent_SaysWhatTheRowHolds(string state, string expectedBar)
        {
            FindingDetail detail = DetailIn(state) with { Events = Array.Empty<FindingEventRow>() };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                Assert.That(TextOf(page.Find("[role='status']")), Is.EqualTo(expectedBar));
            }
        }

        // A reason is the person's own text, shown as text: markup in it is never run
        [Test]
        public void Render_StateBar_ShowsTheReasonAsText()
        {
            FindingDetail detail = DetailIn("SuppressedForGood") with { SuppressionReason = "<b>bold</b> & <script>alert(1)</script>" };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement bar = page.Find("[role='status']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(bar), Does.Contain("<b>bold</b> & <script>alert(1)</script>"));
                    Assert.That(bar.QuerySelector("script"), Is.Null);
                    Assert.That(bar.QuerySelectorAll("b"), Is.Empty);
                }
            }
        }

        // Where
        // -----------------------------------------------------------------------------------------------------------------

        // The repository links to its own findings, the branch is the repository's default, the path and the line are as the
        // scanner wrote them (decision 37)
        [Test]
        public void Render_Where_ShowsBranchPathAndLine()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4);
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IReadOnlyList<(string Label, IElement Value)> rows = Rows(page, "Where");
                IElement repository = rows[0].Value;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find("section[aria-label='Where'] h2").TextContent, Is.EqualTo("Where"));
                    Assert.That(rows.Select(row => row.Label), Is.EqualTo(new[] { "Repository", "Branch", "File", "Line" }));
                    Assert.That(TextOf(repository), Is.EqualTo("ProblemApp · Kudos Wall"));
                    Assert.That(repository.QuerySelector("a")!.GetAttribute("href"), Is.EqualTo("/findings?repo=4"));
                    Assert.That(TextOf(repository.QuerySelector("a")!), Is.EqualTo("ProblemApp"));
                    Assert.That(TextOf(rows[1].Value), Is.EqualTo("main"));
                    Assert.That(rows[1].Value.ClassName, Does.Contain("mono"));
                    Assert.That(TextOf(rows[2].Value), Is.EqualTo("Data/UserRepository.cs"));
                    Assert.That(rows[2].Value.QuerySelector(".path")!.ClassName, Does.Contain("mono"));
                    Assert.That(TextOf(rows[3].Value), Is.EqualTo("12"));
                    Assert.That(rows[3].Value.ClassName, Does.Contain("mono"));
                }
            }
        }

        // A finding with no line, as a package's is not always, shows a hyphen (decision 37)
        [Test]
        public void Render_Where_WithNoLine_ShowsAHyphen()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4) with { LineNumber = null };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                Assert.That(TextOf(Rows(page, "Where")[3].Value), Is.EqualTo("-"));
            }
        }

        // The two victim-repo rows in Kudos Wall are told apart by the start of their Azure DevOps ID, as the grid does it
        [Test]
        public void Render_Where_ForATwin_AddsTheStartOfTheAzureDevOpsId()
        {
            FindingDetail detail = SampleFindings.Detail(40, 1) with { IsTwin = true };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement repository = Rows(page, "Where")[0].Value;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(repository), Is.EqualTo("victim-repo · Kudos Wall · a94e21f6"));
                    Assert.That(repository.QuerySelector("a")!.GetAttribute("href"), Is.EqualTo("/findings?repo=1"));
                }
            }
        }

        // What
        // -----------------------------------------------------------------------------------------------------------------

        // The rule's title, the scanner's message as it wrote it, then the catalog's two paragraphs. The message ends in a
        // Microsoft Learn address, which stays plain text (decision 37).
        [Test]
        public void Render_What_ForAKnownRule_ShowsTheTitleMessageWhyAndHow()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4);
            FindingRule rule = FindingRules.For("CP001");
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement what = page.Find("section[aria-label='What']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(what.QuerySelector("h2")!.TextContent, Is.EqualTo("What"));
                    Assert.That(what.QuerySelectorAll("h3").Select(TextOf), Is.EqualTo(new[] { "SQL built from strings", "Why it matters", "How to fix" }));
                    Assert.That(what.QuerySelectorAll("p").Select(TextOf), Is.EqualTo(new[] { SampleFindings.Cp001Message, rule.WhyItMatters, rule.HowToFix }));
                    Assert.That(TextOf(what), Does.Contain("https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca2100"));
                    Assert.That(what.QuerySelectorAll("a"), Is.Empty);
                }
            }
        }

        // A rule the catalog does not know, such as one added to the scanner later, shows its own id and what the scanner
        // wrote, with no Why or How, and never fails (decision 13)
        [Test]
        public void Render_What_ForAnUnknownRule_ShowsItsIdAndNoWhyOrHow()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4) with { RuleId = "CP099", Message = "A rule added after this page was written" };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement what = page.Find("section[aria-label='What']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(what.QuerySelectorAll("h3").Select(TextOf), Is.EqualTo(new[] { "CP099" }));
                    Assert.That(what.QuerySelectorAll("p").Select(TextOf), Is.EqualTo(new[] { "A rule added after this page was written" }));
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("CP099"));
                }
            }
        }

        // Evidence
        // -----------------------------------------------------------------------------------------------------------------

        // A secret shows its rule and the masked preview, and says the raw value is never kept. The hash of the value is not on
        // the record, so no page can show one: nowhere in the markup is there a run of 64 hex digits (decision 5).
        [Test]
        public void Render_Evidence_Secret_ShowsTheMaskedPreviewOnly()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4, Severity.Critical) with
            {
                ScannerType = ScannerType.Secret,
                RuleId = "SEC001",
                FilePath = "deploy/id_rsa",
                LineNumber = 1,
                Message = "Private key",
                MaskedPreview = "MIIE****"
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IReadOnlyList<(string Label, IElement Value)> rows = Rows(page, "Evidence");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find("section[aria-label='Evidence'] h2").TextContent, Is.EqualTo("Evidence"));
                    Assert.That(rows.Select(row => (row.Label, TextOf(row.Value))), Is.EqualTo(new[]
                    {
                        ("Rule", "Private key"),
                        ("Masked preview", "MIIE****"),
                        ("Raw value", "Never stored or shown.")
                    }));
                    Assert.That(rows[1].Value.ClassName, Does.Contain("mono"));
                    Assert.That(Regex.IsMatch(page.Markup, "[0-9a-fA-F]{64}"), Is.False, "A 64-digit hex string is a SHA-256");
                    Assert.That(page.Find("section[aria-label='Evidence']").QuerySelectorAll("a"), Is.Empty);
                }
            }
        }

        // A package shows the package and the version found, with a link to the advisory, or for a deprecated package to its
        // page, that opens in a new tab and gives the page it opens nothing to work back with (decision 37)
        [TestCase("PKG001", "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w", "Advisory")]
        [TestCase("PKG002", "https://www.nuget.org/packages/Newtonsoft.Json/12.0.1", "Package page")]
        public void Render_Evidence_Package_LinksTheAdvisory(string ruleId, string address, string linkText)
        {
            FindingDetail detail = SampleFindings.Detail(40, 4) with
            {
                ScannerType = ScannerType.Package,
                RuleId = ruleId,
                PackageName = "Newtonsoft.Json",
                PackageVersion = "12.0.1",
                AdvisoryUrl = address
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement evidence = page.Find("section[aria-label='Evidence']");
                IElement link = evidence.QuerySelectorAll("a").Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page, "Evidence").Select(row => (row.Label, TextOf(row.Value))), Is.EqualTo(new[]
                    {
                        ("Package", "Newtonsoft.Json"),
                        ("Version found", "12.0.1")
                    }));
                    Assert.That(Rows(page, "Evidence").Select(row => row.Value.ClassName), Has.All.Contain("mono"));
                    Assert.That(TextOf(link), Is.EqualTo(linkText));
                    Assert.That(link.GetAttribute("href"), Is.EqualTo(address));
                    Assert.That(link.GetAttribute("target"), Is.EqualTo("_blank"));
                    Assert.That(link.GetAttribute("rel"), Is.EqualTo("noopener noreferrer"));
                }
            }
        }

        // Only an absolute https address is drawn as a link: the address is the scanner's, from a feed, and a javascript: or
        // relative one would not go where a link promises (decision 37)
        [TestCase("http://github.com/advisories/GHSA-hh2w-p6rv-4g7w")]
        [TestCase("javascript:alert(1)")]
        [TestCase("ftp://example.com/advisory")]
        [TestCase("/advisories/GHSA-hh2w-p6rv-4g7w")]
        [TestCase("GHSA-hh2w-p6rv-4g7w")]
        [TestCase("")]
        [TestCase(null)]
        public void Render_Evidence_Package_DrawsNoLinkForAnAddressThatIsNotHttps(string? address)
        {
            FindingDetail detail = SampleFindings.Detail(40, 4) with
            {
                ScannerType = ScannerType.Package,
                RuleId = "PKG001",
                PackageName = "Newtonsoft.Json",
                PackageVersion = "12.0.1",
                AdvisoryUrl = address
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement evidence = page.Find("section[aria-label='Evidence']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(evidence.QuerySelectorAll("a"), Is.Empty);
                    Assert.That(Rows(page, "Evidence").Select(row => row.Label), Is.EqualTo(new[] { "Package", "Version found" }));
                }
            }
        }

        // The scanner keeps no copy of the code, so the page says where to look, at the line when it has one (decision 37)
        [TestCase(12, "The scanner keeps no copy of the code. Open the file at line 12 to see it.")]
        [TestCase(null, "The scanner keeps no copy of the code. Open the file to see it.")]
        public void Render_Evidence_CodePattern_SaysNoCodeIsKept(int? line, string expected)
        {
            FindingDetail detail = SampleFindings.Detail(40, 4) with { LineNumber = line };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement evidence = page.Find("section[aria-label='Evidence']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page, "Evidence").Select(row => (row.Label, TextOf(row.Value))), Is.EqualTo(new[] { ("Rule", "SQL built from strings") }));
                    Assert.That(evidence.QuerySelectorAll("p").Select(TextOf), Is.EqualTo(new[] { expected }));
                    Assert.That(evidence.QuerySelector("pre"), Is.Null, "There are no code lines to show");
                }
            }
        }

        // History
        // -----------------------------------------------------------------------------------------------------------------

        // Each event in the words of decision 37: what happened in bold, then the date and who. The scanner's name is "the
        // scanner" and a person's is their own; only a suppression has a reason, and it is quoted.
        [TestCase(FindingEventType.Detected, "scanner", null, "Found", "by the scanner")]
        [TestCase(FindingEventType.Resolved, "scanner", null, "Resolved: no longer found", "by the scanner")]
        [TestCase(FindingEventType.Resolved, "alice", null, "Marked resolved", "by alice")]
        [TestCase(FindingEventType.Reopened, "scanner", null, "Reopened: found again", "by the scanner")]
        [TestCase(FindingEventType.Reopened, "alice", null, "Reopened", "by alice")]
        [TestCase(FindingEventType.Suppressed, "alice", "Not a real key", "Marked false positive", "by alice")]
        [TestCase(FindingEventType.SuppressionExpired, "scanner", null, "False positive expired", "by the scanner")]
        public void Render_History_WordsEachEventByActor(FindingEventType type, string actor, string? detail, string line, string who)
        {
            FindingDetail finding = SampleFindings.Detail(40, 4) with
            {
                Events = new[] { SampleFindings.Event(7, type, new DateTime(2026, 10, 13, 9, 30, 0), actor, detail) }
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(finding), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement item = page.Find("section[aria-label='History'] li");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(item.QuerySelector(".event-title")!), Is.EqualTo(line));
                    Assert.That(TextOf(item.QuerySelector(".event-meta")!), Is.EqualTo("13 Oct · " + who));
                    Assert.That(TooltipOf(page, "event-7-date"), Is.EqualTo("2026-10-13 09:30 UTC"));
                    if (detail is null)
                    {
                        Assert.That(item.QuerySelector(".event-reason"), Is.Null);
                    }
                    else
                    {
                        Assert.That(TextOf(item.QuerySelector(".event-reason")!), Is.EqualTo("\"" + detail + "\""));
                    }
                }
            }
        }

        // Newest first as the query gives them, with the accent on the dot of the newest only, and the captions above and
        // below (decision 37)
        [Test]
        public void Render_History_ListsNewestFirstWithAnAccentDotOnTheFirst()
        {
            FindingDetail finding = SampleFindings.Detail(40, 4) with
            {
                Events = new[]
                {
                    SampleFindings.Event(3, FindingEventType.Resolved, new DateTime(2026, 10, 14, 2, 0, 0)),
                    SampleFindings.Event(2, FindingEventType.Reopened, new DateTime(2026, 10, 13, 2, 0, 0)),
                    SampleFindings.Event(1, FindingEventType.Detected, new DateTime(2025, 12, 31, 2, 0, 0))
                }
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(finding), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                IElement history = page.Find("section[aria-label='History']");
                IReadOnlyList<IElement> items = history.QuerySelectorAll("li").ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(history.QuerySelector("h2")!.TextContent, Is.EqualTo("History"));
                    Assert.That(items.Select(item => TextOf(item.QuerySelector(".event-title")!)), Is.EqualTo(new[] { "Resolved: no longer found", "Reopened: found again", "Found" }));
                    Assert.That(items.Select(item => item.QuerySelector(".dot")!.ClassList.Contains("latest")), Is.EqualTo(new[] { true, false, false }));
                    // A date not in this year says which
                    Assert.That(items.Select(item => TextOf(item.QuerySelector(".event-meta")!)), Is.EqualTo(new[] { "14 Oct · by the scanner", "13 Oct · by the scanner", "31 Dec 2025 · by the scanner" }));
                    Assert.That(history.QuerySelectorAll("p").Select(TextOf), Is.EqualTo(new[]
                    {
                        "Newest first. Times are UTC in the tooltip.",
                        "Marking it false positive or resolved adds a row here with who did it and why."
                    }));
                }
            }
        }

        // Back
        // -----------------------------------------------------------------------------------------------------------------

        // The breadcrumb goes back to the Findings page as the person last left it, filters and all (decision 35)
        [Test]
        public void Breadcrumb_GoesBackToTheListsLastAddress()
        {
            FindingsListAddress list = new FindingsListAddress();
            list.Remember("findings?repo=4&severity=Critical&status=All&q=sql");
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4)), out _, out _, out _, list))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                Assert.That(page.Find("nav[aria-label='Breadcrumb'] fluent-link").GetAttribute("href"), Is.EqualTo("/findings?repo=4&severity=Critical&status=All&q=sql"));
            }
        }

        // A finding opened from a pasted link has no list behind it, so the breadcrumb goes to the bare list
        [Test]
        public void Breadcrumb_WithNoListVisited_GoesToTheBareList()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4)), out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                Assert.That(page.Find("nav[aria-label='Breadcrumb'] fluent-link").GetAttribute("href"), Is.EqualTo("/findings"));
            }
        }

        // A wrong link has two ways back, the breadcrumb and its own link, and both go to the list as it was left
        [Test]
        public void Render_ForAnUnknownId_GoesBackToTheListsLastAddress()
        {
            FindingsListAddress list = new FindingsListAddress();
            list.Remember("findings?status=Resolved");
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(null), out _, out _, out _, list))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 9999);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find("nav[aria-label='Breadcrumb'] fluent-link").GetAttribute("href"), Is.EqualTo("/findings?status=Resolved"));
                    Assert.That(page.Find("section[aria-label='Not found'] a").GetAttribute("href"), Is.EqualTo("/findings?status=Resolved"));
                }
            }
        }

        // Live
        // -----------------------------------------------------------------------------------------------------------------

        // A scan, or another person's triage, changes the finding while its page is open: the page reads again every 10 seconds
        // and shows what it finds, with no reload (decision 38)
        [Test]
        public void ReRead_ShowsANewState()
        {
            FindingDetail open = SampleFindings.Detail(40, 4);
            FindingDetail resolved = DetailIn("ResolvedByTheScanner");
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(open),
                _ => Task.FromResult<FindingDetail?>(resolved));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                string before = TextOf(page.Find(".title-line .finding-status fluent-badge"));
                bool hadABar = page.FindAll("[role='status']").Count > 0;

                clock.Advance(TimeSpan.FromSeconds(9));
                Assert.That(queries.GetCalls, Is.EqualTo(1), "Not before the 10 seconds are up");
                clock.Advance(TimeSpan.FromSeconds(1));
                page.WaitForState(() => page.FindAll("[role='status']").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(before, Is.EqualTo("Open"));
                    Assert.That(hadABar, Is.False);
                    Assert.That(TextOf(page.Find(".title-line .finding-status fluent-badge")), Is.EqualTo("Resolved"));
                    Assert.That(TextOf(page.Find("[role='status']")), Is.EqualTo("Resolved: the scan on 14 Oct no longer found it."));
                    Assert.That(queries.GetIds, Is.EqualTo(new[] { 40, 40 }));
                }
            }
        }

        // A finding that was not there and then is, as one the scanner has just found, replaces the not found page
        [Test]
        public void ReRead_AfterNotFound_ShowsTheFindingOnceItExists()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(null),
                _ => Task.FromResult<FindingDetail?>(SampleFindings.Detail(40, 4)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                bool wasNotFound = page.FindAll("section[aria-label='Not found']").Count == 1;

                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => page.FindAll("h1").Count == 1 && page.FindAll("section[aria-label='Not found']").Count == 0);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(wasNotFound, Is.True);
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("SQL built from strings"));
                }
            }
        }

        // Back or Forward between two findings: Blazor keeps this component and gives it the other Id. It must read that
        // finding and show it, and until it has, show nothing of the first under the second's number (Issue 5 plan, Review
        // Focus 2).
        [Test]
        public void Id_Changed_ReadsTheNewFinding()
        {
            FindingDetail first = SampleFindings.Detail(40, 4);
            FindingDetail second = SampleFindings.Detail(41, 5, Severity.Critical) with
            {
                ScannerType = ScannerType.Secret,
                RuleId = "SEC001",
                FilePath = "deploy/id_rsa",
                LineNumber = 1,
                Message = "Private key",
                MaskedPreview = "MIIE****"
            };
            TaskCompletionSource<FindingDetail?> secondRead = new TaskCompletionSource<FindingDetail?>();
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(id => id == 40 ? Task.FromResult<FindingDetail?>(first) : secondRead.Task);
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                string firstName = TextOf(page.Find("h1"));

                page.Render(parameters => parameters.Add(component => component.Id, 41));

                // The second finding's read is still running: the first one's details are gone, and the page is loading
                string whileReading = page.Markup;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(firstName, Is.EqualTo("SQL built from strings"));
                    Assert.That(page.FindAll("h1, .card"), Is.Empty);
                    Assert.That(whileReading, Does.Not.Contain("Data/UserRepository.cs"));
                    Assert.That(whileReading, Does.Not.Contain("SQL built from strings"));
                    Assert.That(TextOf(page.Find("nav[aria-label='Breadcrumb'] [aria-current='page']")), Is.EqualTo("Finding 41"));
                    Assert.That(page.FindAll("section[aria-label='Loading']"), Has.Count.EqualTo(1));
                    Assert.That(queries.GetIds, Is.EqualTo(new[] { 40, 41 }));
                }

                secondRead.SetResult(second);
                page.WaitForState(() => page.FindAll("h1").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("Private key"));
                    Assert.That(TextOf(Rows(page, "Where")[2].Value), Is.EqualTo("deploy/id_rsa"));
                    Assert.That(TextOf(Rows(page, "Where")[0].Value), Is.EqualTo("DynamicsWorkbench · Kudos Wall"));
                    Assert.That(TextOf(Rows(page, "Evidence")[1].Value), Is.EqualTo("MIIE****"));
                    Assert.That(page.Markup, Does.Not.Contain("Data/UserRepository.cs"));
                    Assert.That(TabTitle(context, page), Is.EqualTo("Private key · Code Repo Analysis"));
                }

                // And every read from then on is for the new finding
                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => queries.GetCalls == 3);
                Assert.That(queries.GetIds, Is.EqualTo(new[] { 40, 41, 41 }));
            }
        }

        // The first finding's read may still be running when the Id changes: it answers late, and the answer is for a
        // finding no longer shown, so it is never drawn under the new number
        [Test]
        public async Task Id_Changed_WhileTheOldReadIsStillRunning_NeverShowsTheOldAnswer()
        {
            FindingDetail first = SampleFindings.Detail(40, 4);
            FindingDetail second = SampleFindings.Detail(41, 5, Severity.Critical) with { RuleId = "CP003", FilePath = "src/Http/Client.cs" };
            TaskCompletionSource<FindingDetail?> firstRead = new TaskCompletionSource<FindingDetail?>();
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(id => id == 40 ? firstRead.Task : Task.FromResult<FindingDetail?>(second));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = Open(context, 40);

                page.Render(parameters => parameters.Add(component => component.Id, 41));
                page.WaitForState(() => page.FindAll("h1").Count == 1);
                firstRead.SetResult(first);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("Certificate validation switched off"));
                    Assert.That(TextOf(Rows(page, "Where")[2].Value), Is.EqualTo("src/Http/Client.cs"));
                    Assert.That(page.Markup, Does.Not.Contain("Data/UserRepository.cs"));
                    Assert.That(TextOf(page.Find("nav[aria-label='Breadcrumb'] [aria-current='page']")), Is.EqualTo("Certificate validation switched off"));
                }
            }
        }

        // A finding that was found and then another that is not: the first one's details do not stay under the second's number
        [Test]
        public void Id_Changed_ToAnUnknownFinding_SaysNotFoundAndKeepsNothingOfTheOld()
        {
            FakeFindingQueries queries = new FakeFindingQueries().WithDetailsById(SampleFindings.Detail(40, 4));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                page.Render(parameters => parameters.Add(component => component.Id, 9999));
                page.WaitForState(() => page.FindAll("section[aria-label='Not found']").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("section[aria-label='Not found'] h1")), Is.EqualTo("No finding with ID 9999"));
                    Assert.That(page.FindAll(".card, .header"), Is.Empty);
                    Assert.That(page.Markup, Does.Not.Contain("Data/UserRepository.cs"));
                }
            }
        }

        // Parameters set again with the Id it already has, as a parent drawing again does, read nothing more
        [Test]
        public void Id_Unchanged_ReadsNothingMore()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                page.Render(parameters => parameters.Add(component => component.Id, 40));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.GetCalls, Is.EqualTo(1));
                    Assert.That(page.FindAll("h1"), Has.Count.EqualTo(1));
                }
            }
        }

        // Prerendering read and persisted the finding; the interactive render uses it, so a page view reads once (decision 38)
        [Test]
        public void Render_AfterPrerendering_UsesThePersistedFinding()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4) with { RuleId = "CP003" });
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(FindingDetailPage.PersistedStateKey, new FindingDetailPage.PersistedState(40, SampleFindings.Detail(40, 4), NotFound: false, ReadFailed: false));

                IRenderedComponent<FindingDetailPage> page = Open(context, 40);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("SQL built from strings"));
                    Assert.That(page.FindAll("section[aria-label='Loading']"), Is.Empty);
                    Assert.That(queries.GetCalls, Is.Zero);
                }
            }
        }

        // What prerendering read was another finding's: its state counts only for its own Id, so the page reads for itself
        // and never shows the other finding under this number (Issue 5 plan, Review Focus 2)
        [Test]
        public void Render_AfterPrerenderingAnotherFinding_ReadsItsOwn()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4));
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                FindingDetail other = SampleFindings.Detail(41, 5) with { RuleId = "CP003", FilePath = "src/Http/Client.cs" };
                state.Persist(FindingDetailPage.PersistedStateKey, new FindingDetailPage.PersistedState(41, other, NotFound: false, ReadFailed: false));

                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("SQL built from strings"));
                    Assert.That(page.Markup, Does.Not.Contain("src/Http/Client.cs"));
                    Assert.That(queries.GetIds, Is.EqualTo(new[] { 40 }));
                }
            }
        }

        // The same holds for a failure and for not found: they are about the Id they were read for
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Render_AfterPrerenderingAnotherFindingsFailureOrNotFound_ReadsItsOwn(bool readFailed, bool notFound)
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4));
            using (BunitContext context = PageContext(queries, out _, out FakeLogger<FindingDetailPage> logger, out BunitPersistentComponentState state))
            {
                state.Persist(FindingDetailPage.PersistedStateKey, new FindingDetailPage.PersistedState(41, null, notFound, readFailed));

                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("SQL built from strings"));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                    Assert.That(page.FindAll("section[aria-label='Not found']"), Is.Empty);
                    Assert.That(queries.GetCalls, Is.EqualTo(1));
                    Assert.That(logger.Collector.Count, Is.Zero, "The page was not failing, so there is no recovery to log");
                }
            }
        }

        // Prerendering found no such finding: the interactive render shows that without asking again
        [Test]
        public void Render_AfterPrerenderingAnUnknownId_ShowsNotFoundWithoutReading()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(9999, 4));
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(FindingDetailPage.PersistedStateKey, new FindingDetailPage.PersistedState(9999, null, NotFound: true, ReadFailed: false));

                IRenderedComponent<FindingDetailPage> page = Open(context, 9999);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("section[aria-label='Not found'] h1")), Is.EqualTo("No finding with ID 9999"));
                    Assert.That(queries.GetCalls, Is.Zero);
                }
            }
        }

        // A state from a read that had not finished says nothing, so the page reads for itself
        [Test]
        public void Render_AfterAnUnfinishedPrerender_ReadsForItself()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4));
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(FindingDetailPage.PersistedStateKey, new FindingDetailPage.PersistedState(40, null, NotFound: false, ReadFailed: false));

                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("h1")), Is.EqualTo("SQL built from strings"));
                    Assert.That(queries.GetCalls, Is.EqualTo(1));
                }
            }
        }

        // A failure found while prerendering is shown and already logged; the timer tries again (decision 33)
        [Test]
        public void Render_AfterAFailedPrerender_ShowsTheErrorWithoutReadingOrLogging()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<FindingDetailPage> logger, out BunitPersistentComponentState state))
            {
                state.Persist(FindingDetailPage.PersistedStateKey, new FindingDetailPage.PersistedState(40, null, NotFound: false, ReadFailed: true));

                IRenderedComponent<FindingDetailPage> page = Open(context, 40);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                    Assert.That(page.FindAll("section[aria-label='Loading'], h1"), Is.Empty);
                    Assert.That(queries.GetCalls, Is.Zero);
                    Assert.That(logger.Collector.Count, Is.Zero);
                }

                clock.Advance(FindingDetailPage.ReReadInterval);

                page.WaitForState(() => page.FindAll("h1").Count == 1);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(logger.LatestRecord.Message, Is.EqualTo("The finding page can read the scan database again"));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                }
            }
        }

        [Test]
        public void Render_WhenPersistingSavesTheFinding()
        {
            FindingDetail detail = SampleFindings.Detail(40, 4);
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out BunitPersistentComponentState state))
            {
                WhenRead(context, 40);

                state.TriggerOnPersisting();

                bool found = state.TryTake(FindingDetailPage.PersistedStateKey, out FindingDetailPage.PersistedState? saved);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(saved?.Id, Is.EqualTo(40));
                    // The events are a list that is compared by reference in a record, so they are compared apart
                    Assert.That(saved?.Finding?.Events, Is.EqualTo(detail.Events));
                    Assert.That(saved?.Finding is FindingDetail savedFinding ? savedFinding with { Events = detail.Events } : null, Is.EqualTo(detail));
                    Assert.That(saved?.NotFound, Is.False);
                    Assert.That(saved?.ReadFailed, Is.False);
                }
            }
        }

        [Test]
        public void Render_WhenPersistingAnUnknownId_SavesNotFound()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(null), out _, out _, out BunitPersistentComponentState state))
            {
                WhenRead(context, 9999);

                state.TriggerOnPersisting();

                bool found = state.TryTake(FindingDetailPage.PersistedStateKey, out FindingDetailPage.PersistedState? saved);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(saved?.Id, Is.EqualTo(9999));
                    Assert.That(saved?.Finding, Is.Null);
                    Assert.That(saved?.NotFound, Is.True);
                    Assert.That(saved?.ReadFailed, Is.False);
                }
            }
        }

        // The finding is a small record with its events, which travels in the message that starts the circuit: with a long
        // history of 50 events and every text at its column's length it is still well inside the circuit's limit (decision 38)
        [Test]
        public void Render_WhenPersisting_SavesAFindingThatFitsTheCircuitsLimit()
        {
            string longText = new string('x', 1000);
            FindingDetail detail = SampleFindings.Detail(40, 4) with
            {
                FilePath = new string('p', 1024),
                Message = longText,
                SuppressionReason = longText,
                AdvisoryUrl = "https://example.com/" + new string('a', 2000),
                Events = Enumerable.Range(1, 50)
                    .Select(number => SampleFindings.Event(number, FindingEventType.Suppressed, new DateTime(2026, 10, 14, 2, 0, 0), new string('a', 256), longText))
                    .ToList()
            };
            using (BunitContext context = PageContext(FakeFindingQueries.ReturningDetail(detail), out _, out _, out BunitPersistentComponentState state))
            {
                WhenRead(context, 40);

                state.TriggerOnPersisting();

                bool found = state.TryTake(FindingDetailPage.PersistedStateKey, out FindingDetailPage.PersistedState? saved);
                int bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(saved).Length;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(bytes, Is.LessThan(Program.MaximumCircuitMessageBytes / 2));
                }
            }
        }

        // Leaving the page: the timer stops, nothing is read after, and nothing throws (decision 38)
        [Test]
        public async Task Dispose_StopsTheReRead()
        {
            FakeFindingQueries queries = FakeFindingQueries.ReturningDetail(SampleFindings.Detail(40, 4));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                WhenRead(context, 40);
                int readsBefore = queries.GetCalls;

                await context.DisposeComponentsAsync();
                clock.Advance(TimeSpan.FromSeconds(30));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(queries.GetCalls, Is.EqualTo(readsBefore));
                }
            }
        }

        // Microsoft.Data.SqlClient can report a command the page cancelled as a SqlException rather than a cancellation: the
        // page went away, so the read is not a failed one and nothing is logged (decision 33)
        [Test]
        public async Task Dispose_WhileAReadRunsThatThenThrows_LogsNothing()
        {
            TaskCompletionSource<FindingDetail?> reRead = new TaskCompletionSource<FindingDetail?>();
            FakeFindingQueries queries = new FakeFindingQueries().WithDetails(
                _ => Task.FromResult<FindingDetail?>(SampleFindings.Detail(40, 4)),
                _ => reRead.Task);
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<FindingDetailPage> logger, out _))
            {
                IRenderedComponent<FindingDetailPage> page = WhenRead(context, 40);
                clock.Advance(FindingDetailPage.ReReadInterval);
                page.WaitForState(() => queries.GetCalls == 2);

                await context.DisposeComponentsAsync();
                reRead.SetException(new InvalidOperationException("Operation cancelled by user."));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastGetToken.IsCancellationRequested, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // Helpers
        // -----------------------------------------------------------------------------------------------------------------

        // Fluent's context with the page's services: the queries, a clock at Now that only the test moves, a logger the test can
        // read, the list's remembered address (the test's own when it gives one), and the persisted component state a test can
        // play prerendering with
        private static BunitContext PageContext(
            FakeFindingQueries queries,
            out FakeTimeProvider clock,
            out FakeLogger<FindingDetailPage> logger,
            out BunitPersistentComponentState state,
            FindingsListAddress? list = null)
        {
            BunitContext context = FluentTestContext.Create();
            clock = new FakeTimeProvider(Now);
            logger = new FakeLogger<FindingDetailPage>();
            context.Services.AddSingleton<IFindingQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(clock);
            context.Services.AddSingleton<ILogger<FindingDetailPage>>(logger);
            context.Services.AddSingleton(list ?? new FindingsListAddress());
            // The page draws its Mark false positive dialog, which takes the triage
            context.Services.AddSingleton<IFindingTriage>(new FakeFindingTriage());
            state = context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // Fluent's context with the page's services and the triage's: the queries, a clock at Now, and the triage and the toasts'
        // service the test holds. The page draws its own Mark false positive dialog.
        private static BunitContext TriageContext(FakeFindingQueries queries, FakeFindingTriage triage, FakeNotificationService notifications)
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<IFindingQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            context.Services.AddSingleton<ILogger<FindingDetailPage>>(new FakeLogger<FindingDetailPage>());
            context.Services.AddSingleton(new FindingsListAddress());
            context.Services.AddSingleton<IFindingTriage>(triage);
            // After Fluent's own, so the page gets this one
            context.Services.AddSingleton<INotificationService>(notifications);
            context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // Opens the page at this Id, as the router gives it
        private static IRenderedComponent<FindingDetailPage> Open(BunitContext context, int id)
        {
            return context.Render<FindingDetailPage>(parameters => parameters.Add(component => component.Id, id));
        }

        // Opens the page and waits until its first read has ended, whatever it found: the loading panel is gone
        private static IRenderedComponent<FindingDetailPage> WhenRead(BunitContext context, int id)
        {
            IRenderedComponent<FindingDetailPage> page = Open(context, id);
            page.WaitForState(() => page.FindAll("section[aria-label='Loading']").Count == 0);
            return page;
        }

        // Lets everything already queued on the page's dispatcher run, such as the rest of a read a test has just ended: the
        // dispatcher runs its work in order, so this empty work runs after it
        private static async Task AfterQueuedWorkAsync(BunitContext context)
        {
            await context.Renderer.Dispatcher.InvokeAsync(() => { });
        }

        // The header's buttons as a person reads them, each as "Label (appearance)", in order
        private static string Buttons(IRenderedComponent<FindingDetailPage> page)
        {
            return string.Join(", ", page.FindAll(".header .actions fluent-button").Select(button => $"{TextOf(button)} ({button.GetAttribute("appearance")})"));
        }

        // The header's button with this label
        private static IElement HeaderButton(IRenderedComponent<FindingDetailPage> page, string label)
        {
            return page.FindAll(".header .actions fluent-button").Single(button => TextOf(button) == label);
        }

        // Marks the finding false positive from the header through the dialog, and waits until the dialog has gone
        private static void MarkFalsePositiveFromTheHeader(IRenderedComponent<FindingDetailPage> page)
        {
            HeaderButton(page, "Mark false positive").Click();
            page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
            MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
            page.WaitForState(() => !MarkFalsePositiveDialogDriver.IsOpen(page));
        }

        // The action a test names, from the header: Mark false positive through its dialog, or Mark resolved at once
        private static void Act(IRenderedComponent<FindingDetailPage> page, string action)
        {
            if (action == "MarkResolved")
            {
                HeaderButton(page, "Mark resolved").Click();
            }
            else
            {
                MarkFalsePositiveFromTheHeader(page);
            }
        }

        // Finding 40 of ProblemApp, a code pattern, in one of the states decision 36 words. The false positive was marked on
        // 12 Oct 08:52 by alice, for 12 Nov or for good, or until 10 Oct, which has passed; the resolved ones were resolved on
        // 14 Oct, by alice at 09:15 or by the scanner at 02:00. "ReopenedByTheScanner" is a false positive that expired and
        // that the scanner then reopened, so it is Open, with its suppression columns kept for reference.
        private static FindingDetail DetailIn(string state)
        {
            DateTime detected = new DateTime(2026, 10, 12, 2, 0, 0);
            DateTime marked = new DateTime(2026, 10, 12, 8, 52, 0);
            const string reason = "Test fixture, not one of ours.";
            FindingEventRow detectedEvent = SampleFindings.Event(1, FindingEventType.Detected, detected);
            FindingDetail open = SampleFindings.Detail(40, 4);

            switch (state)
            {
                case "SuppressedUntil":
                    return open with
                    {
                        Status = FindingStatus.Suppressed,
                        State = FindingState.Suppressed,
                        SuppressedBy = "alice",
                        SuppressionReason = reason,
                        SuppressedUntilUtc = new DateTime(2026, 11, 12),
                        Events = new[] { SampleFindings.Event(2, FindingEventType.Suppressed, marked, "alice", reason), detectedEvent }
                    };
                case "SuppressedForGood":
                    return open with
                    {
                        Status = FindingStatus.Suppressed,
                        State = FindingState.Suppressed,
                        SuppressedBy = "alice",
                        SuppressionReason = reason,
                        Events = new[] { SampleFindings.Event(2, FindingEventType.Suppressed, marked, "alice", reason), detectedEvent }
                    };
                case "SuppressionExpired":
                    return open with
                    {
                        Status = FindingStatus.Suppressed,
                        State = FindingState.Open,
                        SuppressedBy = "alice",
                        SuppressionReason = reason,
                        SuppressedUntilUtc = new DateTime(2026, 10, 10),
                        Events = new[] { SampleFindings.Event(2, FindingEventType.Suppressed, marked, "alice", reason), detectedEvent }
                    };
                case "ResolvedByAPerson":
                    return open with
                    {
                        Status = FindingStatus.Resolved,
                        State = FindingState.Resolved,
                        ResolvedUtc = new DateTime(2026, 10, 14, 9, 15, 0),
                        Events = new[] { SampleFindings.Event(2, FindingEventType.Resolved, new DateTime(2026, 10, 14, 9, 15, 0), "alice"), detectedEvent }
                    };
                case "ResolvedByTheScanner":
                    return open with
                    {
                        Status = FindingStatus.Resolved,
                        State = FindingState.Resolved,
                        ResolvedUtc = new DateTime(2026, 10, 14, 2, 0, 0),
                        Events = new[] { SampleFindings.Event(2, FindingEventType.Resolved, new DateTime(2026, 10, 14, 2, 0, 0)), detectedEvent }
                    };
                case "ReopenedByTheScanner":
                    return open with
                    {
                        SuppressedBy = "alice",
                        SuppressionReason = reason,
                        SuppressedUntilUtc = new DateTime(2026, 10, 10),
                        Events = new[]
                        {
                            SampleFindings.Event(3, FindingEventType.SuppressionExpired, new DateTime(2026, 10, 11, 2, 0, 0)),
                            SampleFindings.Event(2, FindingEventType.Suppressed, marked, "alice", reason),
                            detectedEvent
                        }
                    };
                default:
                    return open;
            }
        }

        // The definition list of a card as (label, value) pairs, in order
        private static IReadOnlyList<(string Label, IElement Value)> Rows(IRenderedComponent<FindingDetailPage> page, string card)
        {
            return page.Find($"section[aria-label='{card}'] dl").Children
                .Where(child => child.TagName == "DT")
                .Select(term => (TextOf(term), term.NextElementSibling!))
                .ToList();
        }

        // The text of the tooltip anchored on the element with this id
        private static string TooltipOf(IRenderedComponent<FindingDetailPage> page, string anchorId)
        {
            return TextOf(page.Find($"fluent-tooltip[anchor='{anchorId}']"));
        }

        // The page's tab title, from the PageTitle it renders
        private static string TabTitle(BunitContext context, IRenderedComponent<FindingDetailPage> page)
        {
            RenderFragment? title = page.FindComponent<PageTitle>().Instance.ChildContent;
            return WebUtility.HtmlDecode(context.Render(title!).Markup);
        }

        // Text as a person reads it: entities decoded, runs of spaces and line breaks as one space
        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
