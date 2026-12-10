using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Azure;
using Dashboard.Configuration;
using Dashboard.Data;
using Dashboard.Queue;
using Dashboard.Tests.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace Dashboard.Tests.Queue
{
    // One Scan now click: the request built from the row as the database has it now, sent to scan-ondemand within 15
    // seconds, and every way it can fail logged once and reported as NotSent rather than thrown (Issue 3 design,
    // decisions 6, 18 to 22; Review Focus 3)
    [TestFixture]
    public class ScanNowTests
    {
        private const string QueueName = "scan-ondemand";

        // Row 1: victim-repo in Kudos Wall, the repository the end-to-end check scans
        private static readonly Repository Row = SampleRepositories.WithId(1);

        private FakeRepositoryListQueries _queries = null!;
        private FakeQueueClient _queue = null!;
        private FakeTimeProvider _clock = null!;
        private FakeLogger<ScanNow> _logger = null!;
        private ScanNow _scanNow = null!;

        [SetUp]
        public void SetUp()
        {
            _queries = new FakeRepositoryListQueries();
            _queries.Repositories[Row.Id] = Row;
            _queue = new FakeQueueClient(QueueName);
            _clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero));
            _logger = new FakeLogger<ScanNow>();
            _scanNow = new ScanNow(
                _queries, new ScanRequestSender(_queue), Options.Create(new QueueOptions { Name = QueueName }), _clock, _logger);
        }

        // Decisions 16 and 18: one message, in the scanner's format, from the row as read at the click
        [Test]
        public async Task RequestAsync_SendsOneRequestFromTheRow()
        {
            ScanNowOutcome outcome = await _scanNow.RequestAsync(Row.Id, CancellationToken.None);

            Assert.That(_queue.Sent, Has.Count.EqualTo(1));
            string body = _queue.Sent[0].Text;
            using (JsonDocument message = JsonDocument.Parse(body))
            {
                JsonElement root = message.RootElement;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(outcome, Is.EqualTo(ScanNowOutcome.Sent));
                    Assert.That(ScanRequestContract.ProblemsWith(body), Is.Empty);
                    Assert.That(root.GetProperty("repositoryId").GetString(), Is.EqualTo("a94e21f6-edd0-4fa7-be1e-100495de6249"));
                    Assert.That(root.GetProperty("projectName").GetString(), Is.EqualTo("Kudos Wall"));
                    Assert.That(root.GetProperty("repositoryName").GetString(), Is.EqualTo("victim-repo"));
                    Assert.That(root.GetProperty("defaultBranch").GetString(), Is.EqualTo("main"));
                }
            }
        }

        // A new correlation ID for each click, so each scan can be found on its own (decision 16)
        [Test]
        public async Task RequestAsync_MakesANewCorrelationIdEachTime()
        {
            await _scanNow.RequestAsync(Row.Id, CancellationToken.None);
            await _scanNow.RequestAsync(Row.Id, CancellationToken.None);

            List<Guid> ids = _queue.Sent.Select(sent => CorrelationIdOf(sent.Text)).ToList();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ids, Has.Count.EqualTo(2));
                Assert.That(ids, Is.Unique);
                Assert.That(ids, Has.None.EqualTo(Guid.Empty));
            }
        }

        // Decision 22: the scanner's property names, so one query on CorrelationId joins the click to the scan
        [Test]
        public async Task RequestAsync_LogsTheCorrelationWithTheRepository()
        {
            await _scanNow.RequestAsync(Row.Id, CancellationToken.None);

            string correlationId = CorrelationIdOf(_queue.Sent.Single().Text).ToString();
            IReadOnlyList<FakeLogRecord> records = _logger.Collector.GetSnapshot();
            Assert.That(records, Has.Count.EqualTo(1));
            FakeLogRecord queued = records[0];
            using (Assert.EnterMultipleScope())
            {
                Assert.That(queued.Level, Is.EqualTo(LogLevel.Information));
                Assert.That(queued.Message, Is.EqualTo("Queued Kudos Wall/victim-repo with correlation " + correlationId + " for Scan now"));
                Assert.That(ValueOf(queued, "CorrelationId"), Is.EqualTo(correlationId));
                Assert.That(ValueOf(queued, "ProjectName"), Is.EqualTo("Kudos Wall"));
                Assert.That(ValueOf(queued, "RepositoryName"), Is.EqualTo("victim-repo"));
                Assert.That(ValueOf(queued, "RepositoryId"), Is.EqualTo("a94e21f6-edd0-4fa7-be1e-100495de6249"));
            }
        }

        // Decisions 19 and 21: the dashboard never creates the queue, so a missing one is its own line
        [Test]
        public async Task RequestAsync_WhenTheQueueIsMissing_LogsItAndFails()
        {
            _queue.FailSend(1, new RequestFailedException(404, "The specified queue does not exist.", "QueueNotFound", null));

            ScanNowOutcome outcome = await _scanNow.RequestAsync(Row.Id, CancellationToken.None);

            FakeLogRecord error = TheOnlyRecord();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(outcome, Is.EqualTo(ScanNowOutcome.NotSent));
                Assert.That(error.Level, Is.EqualTo(LogLevel.Error));
                Assert.That(error.Message, Is.EqualTo("Scan request not sent: the queue scan-ondemand does not exist"));
                Assert.That(error.Exception, Is.InstanceOf<ScanQueueNotFoundException>());
                Assert.That(ValueOf(error, "CorrelationId"), Is.Not.Null);
            }
        }

        // Decision 21: anything else is one Error with the exception and the request's correlation ID
        [Test]
        public async Task RequestAsync_WhenTheSendFails_LogsItAndFails()
        {
            _queue.FailSend(1, new AggregateException("Retry failed after 6 tries.", new RequestFailedException("Connection refused")));

            ScanNowOutcome outcome = await _scanNow.RequestAsync(Row.Id, CancellationToken.None);

            FakeLogRecord error = TheOnlyRecord();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(outcome, Is.EqualTo(ScanNowOutcome.NotSent));
                Assert.That(error.Level, Is.EqualTo(LogLevel.Error));
                Assert.That(error.Message, Is.EqualTo("Scan request for Kudos Wall/victim-repo could not be sent to scan-ondemand"));
                Assert.That(error.Exception, Is.InstanceOf<ScanQueueUnavailableException>());
                Assert.That(Guid.TryParse(ValueOf(error, "CorrelationId"), out Guid correlationId) && correlationId != Guid.Empty, Is.True);
            }
        }

        // Decision 20: a person waiting at a button hears within 15 seconds, on the injected clock, not the SDK's 40. The
        // line says the limit fired and the queue could not be reached, since the cancellation alone names neither.
        [Test]
        public async Task RequestAsync_WhenTheSendTakesFifteenSeconds_GivesUpAndFails()
        {
            _queue.HoldSends();

            Task<ScanNowOutcome> request = _scanNow.RequestAsync(Row.Id, CancellationToken.None);
            _clock.Advance(ScanNow.SendLimit - TimeSpan.FromMilliseconds(1));
            bool doneBeforeTheLimit = request.IsCompleted;
            _clock.Advance(TimeSpan.FromMilliseconds(1));
            ScanNowOutcome outcome = await request;

            FakeLogRecord error = TheOnlyRecord();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ScanNow.SendLimit, Is.EqualTo(TimeSpan.FromSeconds(15)));
                Assert.That(doneBeforeTheLimit, Is.False);
                Assert.That(outcome, Is.EqualTo(ScanNowOutcome.NotSent));
                Assert.That(_queue.Sent, Is.Empty);
                Assert.That(error.Level, Is.EqualTo(LogLevel.Error));
                Assert.That(error.Message, Is.EqualTo("Scan request for Kudos Wall/victim-repo was not sent to scan-ondemand within 15 seconds: the queue could not be reached"));
                Assert.That(error.Exception, Is.InstanceOf<OperationCanceledException>());
                Assert.That(Guid.TryParse(ValueOf(error, "CorrelationId"), out Guid correlationId) && correlationId != Guid.Empty, Is.True);
            }
        }

        // Review Focus 3: the row was deleted between the list and the click. Nothing is sent, the click fails.
        [Test]
        public async Task RequestAsync_WhenTheRowIsGone_SendsNothingAndFails()
        {
            _queries.Repositories.Clear();

            ScanNowOutcome outcome = await _scanNow.RequestAsync(Row.Id, CancellationToken.None);

            FakeLogRecord error = TheOnlyRecord();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(outcome, Is.EqualTo(ScanNowOutcome.NotSent));
                Assert.That(_queue.Attempts, Is.Zero);
                Assert.That(error.Level, Is.EqualTo(LogLevel.Error));
                Assert.That(error.Message, Is.EqualTo("Scan request not sent: repository 1 could not be read from the scan database"));
                Assert.That(error.GetStructuredStateValue("Id"), Is.EqualTo("1"));
            }
        }

        // Review Focus 3: the database fails at the click
        [Test]
        public async Task RequestAsync_WhenTheReadFails_SendsNothingAndFails()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            _queries.GetFailure = failure;

            ScanNowOutcome outcome = await _scanNow.RequestAsync(Row.Id, CancellationToken.None);

            FakeLogRecord error = TheOnlyRecord();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(outcome, Is.EqualTo(ScanNowOutcome.NotSent));
                Assert.That(_queue.Attempts, Is.Zero);
                Assert.That(error.Level, Is.EqualTo(LogLevel.Error));
                Assert.That(error.Message, Is.EqualTo("Scan request not sent: repository 1 could not be read from the scan database"));
                Assert.That(error.Exception, Is.SameAs(failure));
            }
        }

        // Microsoft.Data.SqlClient can report a command cancelled by the caller as a SqlException rather than a
        // cancellation: the page went away, so it goes through as the caller's cancellation, with nothing sent or logged
        [Test]
        public void RequestAsync_WhenTheCallerCancelsAndTheReadThrowsAnotherException_LetsTheCancellationThrough()
        {
            _queries.GetFailure = new InvalidOperationException("Operation cancelled by user.");

            using (CancellationTokenSource leaving = new CancellationTokenSource())
            {
                leaving.Cancel();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(async () => await _scanNow.RequestAsync(Row.Id, leaving.Token), Throws.InstanceOf<OperationCanceledException>());
                    Assert.That(_queue.Attempts, Is.Zero);
                    Assert.That(_logger.Collector.GetSnapshot(), Is.Empty);
                }
            }
        }

        // The page going away is not a failed send: the caller's own cancellation goes through, and nothing is logged
        [Test]
        public void RequestAsync_WhenTheCallerCancels_LetsTheCancellationThrough()
        {
            _queue.HoldSends();

            using (CancellationTokenSource leaving = new CancellationTokenSource())
            {
                Task<ScanNowOutcome> request = _scanNow.RequestAsync(Row.Id, leaving.Token);
                leaving.Cancel();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(async () => await request, Throws.InstanceOf<OperationCanceledException>());
                    Assert.That(_logger.Collector.GetSnapshot(), Is.Empty);
                }
            }
        }

        private static Guid CorrelationIdOf(string body)
        {
            using (JsonDocument message = JsonDocument.Parse(body))
            {
                return message.RootElement.GetProperty("correlationId").GetGuid();
            }
        }

        // Exactly one line was logged: each failure is logged once
        private FakeLogRecord TheOnlyRecord()
        {
            IReadOnlyList<FakeLogRecord> records = _logger.Collector.GetSnapshot();
            Assert.That(records, Has.Count.EqualTo(1));
            return records[0];
        }

        // A property of the line as Serilog would write it: from the message's own values, or else from the scope it was
        // logged in, the innermost first, as RepoScanner's LogRecordValues reads them (its #62)
        private static string? ValueOf(FakeLogRecord record, string name)
        {
            string? value = record.GetStructuredStateValue(name);
            if (value is not null)
            {
                return value;
            }

            foreach (object? scope in record.Scopes.Reverse())
            {
                if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    foreach (KeyValuePair<string, object?> pair in pairs)
                    {
                        if (pair.Key == name)
                        {
                            return pair.Value?.ToString();
                        }
                    }
                }
            }

            return null;
        }
    }
}
