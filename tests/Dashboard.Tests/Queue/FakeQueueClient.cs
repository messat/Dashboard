using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Dashboard.Tests.Queue
{
    // A QueueClient that keeps what it is sent in memory, so no test reaches Azurite (Issue 3 design, decision 19).
    // The enqueuer's, cut down to the one call ScanRequestSender makes, with HoldSends added for Scan now's 15-second
    // limit (decision 20). Azure's clients have a protected constructor and virtual methods for this.
    internal sealed class FakeQueueClient : QueueClient
    {
        private readonly string _name;
        private readonly Dictionary<int, Exception> _failures = new Dictionary<int, Exception>();
        private bool _holding;

        public FakeQueueClient(string name)
        {
            _name = name;
        }

        public override string Name
        {
            get { return _name; }
        }

        // The sends that succeeded, in order
        public List<(string Text, TimeSpan? VisibilityTimeout, TimeSpan? TimeToLive)> Sent { get; } = new List<(string Text, TimeSpan? VisibilityTimeout, TimeSpan? TimeToLive)>();

        // Every send tried, including those that failed
        public int Attempts { get; private set; }

        // Makes that attempt, counted from 1, throw the exception instead of sending
        public void FailSend(int attempt, Exception exception)
        {
            _failures[attempt] = exception;
        }

        // From now on each send waits until its token is cancelled, then throws as the SDK does, so a test can move a
        // fake clock past the 15-second limit or cancel the caller's token while a send is in flight
        public void HoldSends()
        {
            _holding = true;
        }

        // Registered after Program's own QueueClient, so it wins
        public void ReplaceQueue(IServiceCollection services)
        {
            services.AddSingleton<QueueClient>(this);
        }

        // The overload ScanRequestSender calls. Any other would reach the real client, which this fake never set up.
        public override async Task<Response<SendReceipt>> SendMessageAsync(
            string messageText, TimeSpan? visibilityTimeout = null, TimeSpan? timeToLive = null, CancellationToken cancellationToken = default)
        {
            Attempts++;
            if (_failures.TryGetValue(Attempts, out Exception? failure))
            {
                throw failure;
            }

            if (_holding)
            {
                // A task nothing completes, so only a cancelled token ends the wait, with a TaskCanceledException. No
                // Task.Delay: the wait is on the token, never on a clock (Global Constraints, Timings).
                TaskCompletionSource never = new TaskCompletionSource();
                await never.Task.WaitAsync(cancellationToken);
            }

            Sent.Add((messageText, visibilityTimeout, timeToLive));
            SendReceipt receipt = QueuesModelFactory.SendReceipt(
                "sent-" + Sent.Count, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "receipt", DateTimeOffset.UtcNow);
            return Response.FromValue(receipt, new FakeResponse(201));
        }
    }
}
