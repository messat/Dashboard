using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Dashboard.Tests.Components
{
    // One toast as it was asked for: its intent, success, warning or error; its words; and its action, the label Fluent draws
    // as a link and the callback it runs when the person clicks it (Issue 5 design, decision 47). Both are null for a toast with
    // no action.
    internal sealed record ShownToast(ToastIntent Intent, string Title, string? Message, string? ActionLabel, Func<ToastEventArgs, Task>? Action);

    // Stands in for Fluent's notification service, whose toasts need FluentProviders and the browser: records each success
    // toast the page shows, as its words, title then message, as a person reads them, and every toast, success, warning or
    // error, with its intent and its action, which a test can click. Every member the page does not use refuses, so a new call
    // shows up as a failing test.
    //
    // INotificationService has internal members (its providers' bookkeeping) that no class outside Fluent can implement,
    // so this derives from Fluent's own NotificationService for those and implements every public member again,
    // explicitly, so the page's calls come here and never reach Fluent's.
    internal sealed class FakeNotificationService : NotificationService, INotificationService
    {
        // Fluent's constructor asks for the browser's JavaScript runtime, which these tests never reach
        public FakeNotificationService()
            : base(new ServiceCollection().AddSingleton<IJSRuntime>(new NoBrowser()).BuildServiceProvider())
        {
        }

        public List<string> SuccessToasts { get; } = new List<string>();

        // Every toast, the success toasts and the warning and error toasts Undo shows once its page has gone, each with its
        // intent and its action
        public List<ShownToast> Toasts { get; } = new List<ShownToast>();

        // Clicks the action of the toast at this index, the newest by default, as Fluent does when the person clicks the link:
        // it runs the callback the page gave, and ends when that does. Fluent closes the toast after, which nothing here shows.
        public Task ClickActionAsync(int index = -1)
        {
            ShownToast toast = Toasts[index < 0 ? Toasts.Count + index : index];

            // Fluent gives the callback the toast's own event arguments, which no page reads
            return toast.Action?.Invoke(null!) ?? throw new InvalidOperationException($"The toast \"{toast.Title}\" has no action.");
        }

        Task<ToastResult> INotificationService.ShowSuccessToastAsync(string title, string? message, int? lifetime, string? dismissLabel, Func<ToastEventArgs, Task>? dismissOnClickAsync)
        {
            SuccessToasts.Add(message is null ? title : $"{title} {message}");
            Toasts.Add(new ShownToast(ToastIntent.Success, title, message, dismissLabel, dismissOnClickAsync));

            // Fluent makes ToastResult itself when a toast closes, and the page does not read it
            return Task.FromResult<ToastResult>(null!);
        }

        Task<MessageBarResult> INotificationService.ShowSuccessBarAsync(string title, string? message, string? section)
        {
            throw new NotSupportedException();
        }

        Task<MessageBarResult> INotificationService.ShowWarningBarAsync(string title, string? message, string? section)
        {
            throw new NotSupportedException();
        }

        Task<MessageBarResult> INotificationService.ShowErrorBarAsync(string title, string? message, string? section)
        {
            throw new NotSupportedException();
        }

        Task<MessageBarResult> INotificationService.ShowInfoBarAsync(string title, string? message, string? section)
        {
            throw new NotSupportedException();
        }

        Task<MessageBarResult> INotificationService.ShowMessageBarAsync(MessageBarOptions options)
        {
            throw new NotSupportedException();
        }

        Task<MessageBarResult> INotificationService.ShowMessageBarAsync(Action<MessageBarOptions> options)
        {
            throw new NotSupportedException();
        }

        Task<MessageBarResult> INotificationService.ShowMessageBarAsync<TMessageBar>(MessageBarOptions options)
        {
            throw new NotSupportedException();
        }

        Task<MessageBarResult> INotificationService.ShowMessageBarAsync<TMessageBar>(Action<MessageBarOptions> options)
        {
            throw new NotSupportedException();
        }

        Task INotificationService.CloseAsync(IMessageBarInstance messageBar, object? result)
        {
            throw new NotSupportedException();
        }

        Task<bool> INotificationService.CloseAsync(string id, object? result)
        {
            throw new NotSupportedException();
        }

        Task<int> INotificationService.CloseAllMessageBarsAsync()
        {
            throw new NotSupportedException();
        }

        Task<ToastResult> INotificationService.ShowWarningToastAsync(string title, string? message, int? lifetime, string? dismissLabel, Func<ToastEventArgs, Task>? dismissOnClickAsync)
        {
            Toasts.Add(new ShownToast(ToastIntent.Warning, title, message, dismissLabel, dismissOnClickAsync));
            return Task.FromResult<ToastResult>(null!);
        }

        Task<ToastResult> INotificationService.ShowErrorToastAsync(string title, string? message, int? lifetime, string? dismissLabel, Func<ToastEventArgs, Task>? dismissOnClickAsync)
        {
            Toasts.Add(new ShownToast(ToastIntent.Error, title, message, dismissLabel, dismissOnClickAsync));
            return Task.FromResult<ToastResult>(null!);
        }

        Task<ToastResult> INotificationService.ShowInfoToastAsync(string title, string? message, int? lifetime, string? dismissLabel, Func<ToastEventArgs, Task>? dismissOnClickAsync)
        {
            throw new NotSupportedException();
        }

        Task<ToastResult> INotificationService.ShowProgressToastAsync(string title, string? message, int? lifetime, string? dismissLabel, Func<ToastEventArgs, Task>? dismissOnClickAsync)
        {
            throw new NotSupportedException();
        }

        Task<ToastResult> INotificationService.ShowToastAsync(ToastOptions options)
        {
            throw new NotSupportedException();
        }

        Task<ToastResult> INotificationService.ShowToastAsync(Action<ToastOptions> options)
        {
            throw new NotSupportedException();
        }

        Task<ToastResult> INotificationService.ShowToastAsync<TToast>(ToastOptions options)
        {
            throw new NotSupportedException();
        }

        Task<ToastResult> INotificationService.ShowToastAsync<TToast>(Action<ToastOptions> options)
        {
            throw new NotSupportedException();
        }

        IToastInstance? INotificationService.GetToastInstance(string id)
        {
            throw new NotSupportedException();
        }

        Task INotificationService.CloseAsync(IToastInstance toast, object? result)
        {
            throw new NotSupportedException();
        }

        Task<int> INotificationService.CloseAllToastsAsync()
        {
            throw new NotSupportedException();
        }

        private sealed class NoBrowser : IJSRuntime
        {
            public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
            {
                throw new NotSupportedException();
            }

            public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            {
                throw new NotSupportedException();
            }
        }
    }
}
