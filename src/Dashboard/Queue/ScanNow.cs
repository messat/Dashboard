using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Configuration;
using Dashboard.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dashboard.Queue
{
    // One Scan now click: reads the row, builds its request with a new correlation ID, sends it to scan-ondemand within
    // 15 seconds and logs the outcome (Issue 3 design, decisions 18 to 22). A failure never reaches the page as an
    // exception: it is logged once and the click is NotSent, so the page stays up and shows its message bar. A singleton:
    // it holds nothing per click.
    public sealed class ScanNow : IScanNow
    {
        // How long a click waits for the send, SDK retries included, before it counts as failed (decision 20)
        internal static readonly TimeSpan SendLimit = TimeSpan.FromSeconds(15);

        private readonly IRepositoryListQueries _queries;
        private readonly ScanRequestSender _sender;
        private readonly string _queueName;
        private readonly TimeProvider _timeProvider;
        private readonly ILogger<ScanNow> _logger;

        public ScanNow(IRepositoryListQueries queries, ScanRequestSender sender, IOptions<QueueOptions> queue, TimeProvider timeProvider, ILogger<ScanNow> logger)
        {
            _queries = queries;
            _sender = sender;
            _queueName = queue.Value.Name;
            _timeProvider = timeProvider;
            _logger = logger;
        }

        public async Task<ScanNowOutcome> RequestAsync(int repositoryId, CancellationToken cancellationToken)
        {
            // The row as the database has it now, not the grid's copy, which can be 10 seconds old (decision 18)
            Repository? repository;
            try
            {
                repository = await _queries.GetAsync(repositoryId, cancellationToken);
            }
            catch (Exception exception) when (cancellationToken.IsCancellationRequested)
            {
                // The page went away mid-read. Microsoft.Data.SqlClient can report a cancelled command as a SqlException,
                // so whatever the read threw goes through as the caller's own cancellation, unlogged: it is not a failed
                // read (Issue 3 plan, Review Focus 5)
                if (exception is OperationCanceledException)
                {
                    throw;
                }

                throw new OperationCanceledException("The read was cancelled by the caller.", exception, cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Scan request not sent: repository {Id} could not be read from the scan database", repositoryId);
                return ScanNowOutcome.NotSent;
            }

            if (repository is null)
            {
                // Deleted since the page read it (Review Focus 3): the same line, with no exception to give
                _logger.LogError("Scan request not sent: repository {Id} could not be read from the scan database", repositoryId);
                return ScanNowOutcome.NotSent;
            }

            // A new correlation ID per click, which the scanner keeps on its scan run and log lines (decision 16)
            ScanRequest request = ScanRequest.For(repository, Guid.NewGuid());

            // Every line about this request carries its correlation ID and repository under the scanner's property names,
            // so one query on CorrelationId joins the click to the scan (decisions 21 and 22). Serilog makes each pair a
            // property of the line, as RepoScanner's ScanLogScope does.
            using (_logger.BeginScope(LogScope(request)))
            {
                return await SendAsync(request, cancellationToken);
            }
        }

        private async Task<ScanNowOutcome> SendAsync(ScanRequest request, CancellationToken cancellationToken)
        {
            // The limit runs on the injected clock, so tests move it by hand rather than wait (decision 32)
            using (CancellationTokenSource limit = new CancellationTokenSource(SendLimit, _timeProvider))
            {
                using (CancellationTokenSource send = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token))
                {
                    try
                    {
                        await _sender.SendAsync(request, send.Token);
                    }
                    catch (ScanQueueNotFoundException exception)
                    {
                        _logger.LogError(exception, "Scan request not sent: the queue {QueueName} does not exist", _queueName);
                        return ScanNowOutcome.NotSent;
                    }
                    catch (OperationCanceledException exception) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                    {
                        // The limit fired, not the caller: the SDK was still retrying a queue it could not reach, and the
                        // cancellation it throws names neither, so the line says both. Still in the scope, so it carries
                        // the CorrelationId. If the message did reach the queue, a second request is harmless (decisions
                        // 6, 20 and 21).
                        _logger.LogError(exception, "Scan request for {ProjectName}/{RepositoryName} was not sent to {QueueName} within 15 seconds: the queue could not be reached",
                            request.ProjectName, request.RepositoryName, _queueName);
                        return ScanNowOutcome.NotSent;
                    }
                    catch (Exception exception) when (!IsCallersCancellation(exception, cancellationToken))
                    {
                        // Any other failure of the send (decision 21)
                        _logger.LogError(exception, "Scan request for {ProjectName}/{RepositoryName} could not be sent to {QueueName}",
                            request.ProjectName, request.RepositoryName, _queueName);
                        return ScanNowOutcome.NotSent;
                    }
                }
            }

            // Logged only once sent, so each line is a request on the queue (decision 22)
            _logger.LogInformation("Queued {ProjectName}/{RepositoryName} with correlation {CorrelationId} for Scan now",
                request.ProjectName, request.RepositoryName, request.CorrelationId);
            return ScanNowOutcome.Sent;
        }

        // The caller's own cancellation, such as the page going away, is not a failed send: it goes through, unlogged
        private static bool IsCallersCancellation(Exception exception, CancellationToken cancellationToken)
        {
            return exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
        }

        private static Dictionary<string, object> LogScope(ScanRequest request)
        {
            return new Dictionary<string, object>
            {
                ["CorrelationId"] = request.CorrelationId,
                ["ProjectName"] = request.ProjectName,
                ["RepositoryName"] = request.RepositoryName,
                // The Azure DevOps ID, as the scanner names it, not the row's Id
                ["RepositoryId"] = request.RepositoryId
            };
        }
    }
}
