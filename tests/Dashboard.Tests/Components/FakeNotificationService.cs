using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Dashboard.Tests.Components
{
    // Stands in for Fluent's notification service, whose toasts need FluentProviders and the browser: records the text of
    // each success toast the page shows, title then message, as a person reads it. Every member the page does not use
    // refuses, so a new call shows up as a failing test.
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

        Task<ToastResult> INotificationService.ShowSuccessToastAsync(string title, string? message, int? lifetime, string? dismissLabel, Func<ToastEventArgs, Task>? dismissOnClickAsync)
        {
            SuccessToasts.Add(message is null ? title : $"{title} {message}");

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
            throw new NotSupportedException();
        }

        Task<ToastResult> INotificationService.ShowErrorToastAsync(string title, string? message, int? lifetime, string? dismissLabel, Func<ToastEventArgs, Task>? dismissOnClickAsync)
        {
            throw new NotSupportedException();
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
