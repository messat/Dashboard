using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Azure;
using Azure.Identity;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;

namespace Dashboard.Queue
{
    // Sends one scan request, turning Azure's failures into the two ScanNow logs (Issue 3 design, decisions 19 and 21).
    // Anything else, a cancelled send or a bug, goes through unchanged. The enqueuer's (DASH-ADR-001), unchanged but for
    // its namespace and comments. The enqueuer's docs/design/2026-10-08-scan-request-sending.md explains each catch.
    public sealed class ScanRequestSender
    {
        private readonly QueueClient _queue;

        public ScanRequestSender(QueueClient queue)
        {
            _queue = queue;
        }

        public async Task SendAsync(ScanRequest request, CancellationToken cancellationToken)
        {
            string body = ScanRequestWriter.Write(request);
            try
            {
                // Visible at once, with Azure's default lifetime of 7 days (Issue 3 design, decision 19). The SDK retries
                // a failed send itself, 5 times; ScanNow's token stops it after 15 seconds (decision 20).
                await _queue.SendMessageAsync(body, visibilityTimeout: null, timeToLive: null, cancellationToken);
            }
            catch (RequestFailedException exception) when (exception.ErrorCode == QueueErrorCode.QueueNotFound)
            {
                throw new ScanQueueNotFoundException(_queue.Name, exception);
            }
            catch (RequestFailedException exception) when (exception.Status != 0)
            {
                // The status and error code only: the SDK's own message runs to many lines, with every response header.
                // Status 0 means Azure never answered, so it is left to the catch for an unreachable queue below.
                string answer = string.IsNullOrEmpty(exception.ErrorCode)
                    ? "Azure answered " + exception.Status + "."
                    : "Azure answered " + exception.Status + " (" + exception.ErrorCode + ").";
                throw new ScanQueueUnavailableException(Problem(request, answer), exception);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The caller cancelled, or ScanNow's 15-second limit fired: ScanNow tells the two apart (decision 20)
                throw;
            }
            catch (Exception exception) when (IsQueueUnreachable(exception))
            {
                // Stopped part way through the retries, Azure.Core reports the cancellation inside an AggregateException
                // with the earlier failures, but it is still a cancellation, for ScanNow to tell apart as above
                cancellationToken.ThrowIfCancellationRequested();

                // The messages can run to many lines, so only the first is kept
                throw new ScanQueueUnavailableException(Problem(request, FirstLine(exception.Message)), exception);
            }
        }

        // How the storage SDK reports a queue it could not reach, or an identity that got no token, once its retries
        // are spent. Several failed tries come as an AggregateException; a lone last try, after the others were answered
        // 5xx, comes bare: a RequestFailedException with status 0, an IOException, or the SDK's own network timeout as a
        // cancellation the caller did not ask for (the enqueuer's final review, finding 1). Anything else, such as a
        // bug, goes through unchanged, with its stack trace.
        private static bool IsQueueUnreachable(Exception exception)
        {
            return exception is AggregateException
                || exception is AuthenticationFailedException
                || exception is RequestFailedException
                || exception is IOException
                || exception is OperationCanceledException;
        }

        private string Problem(ScanRequest request, string reason)
        {
            return "The scan request for " + request.ProjectName + "/" + request.RepositoryName + " could not be sent to " + _queue.Name + ": " + reason;
        }

        private static string FirstLine(string text)
        {
            using (StringReader reader = new StringReader(text))
            {
                return reader.ReadLine() ?? string.Empty;
            }
        }
    }
}
