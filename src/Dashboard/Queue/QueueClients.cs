using System;
using Azure.Identity;
using Azure.Storage.Queues;
using Dashboard.Configuration;

namespace Dashboard.Queue
{
    // Builds the client for Dashboard:Queue from the validated settings (Issue 1 design, decision 14), as the enqueuer's
    // QueueClients does. Building it makes no network call, and the dashboard never creates a queue.
    public static class QueueClients
    {
        public static QueueClient Create(QueueOptions options)
        {
            // Messages are plain text, not Base64, as the scanner reads them. None is the SDK's default;
            // it is set here so that it cannot change unnoticed.
            QueueClientOptions clientOptions = new QueueClientOptions { MessageEncoding = QueueMessageEncoding.None };

            if (!string.IsNullOrWhiteSpace(options.ServiceUri))
            {
                // Azure: no secret, the app's managed identity. AZURE_CLIENT_ID picks id-dashboard (RepoScanner ADR-014).
                // QueueOptions has already checked that ServiceUri is an absolute https URL.
                Uri queueUri = new QueueUriBuilder(new Uri(options.ServiceUri)) { QueueName = options.Name }.ToUri();
                return new QueueClient(queueUri, new DefaultAzureCredential(), clientOptions);
            }

            // Local: Azurite's connection string. QueueOptions requires one of the two, so this is only reached without
            // one if the settings were never validated.
            string connectionString = options.ConnectionString
                ?? throw new InvalidOperationException("Dashboard:Queue:ConnectionString or Dashboard:Queue:ServiceUri must be set.");
            return new QueueClient(connectionString, options.Name, clientOptions);
        }
    }
}
