using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Dashboard.Tests.Components
{
    // Works the Mark false positive dialog as a person does, in whatever hosts it: the dialog itself in its own tests, or the
    // page that opens it (Issue 5 design, decision 39). The dialog element stays in the page when closed, so whether it is
    // open is the dialog's own word for it.
    internal static class MarkFalsePositiveDialogDriver
    {
        // Fluent's call that hides a dialog, made by Cancel, Close and a save; Escape is the browser's own
        public const string HideCall = "Microsoft.FluentUI.Blazor.Components.Dialog.Hide";

        public const string ShowCall = "Microsoft.FluentUI.Blazor.Components.Dialog.Show";

        // Whether the dialog is open: from its opening until it answers
        public static bool IsOpen<THost>(IRenderedComponent<THost> host)
            where THost : class, IComponent
        {
            return Dialog(host).IsOpen;
        }

        // Types into the reason as the browser reports it: Fluent's immediate input raises its own event with the text
        public static void Type<THost>(IRenderedComponent<THost> host, string text)
            where THost : class, IComponent
        {
            host.Find("fluent-dialog.mark-false-positive fluent-textarea").TriggerEvent("ontextimmediate", new ChangeEventArgs { Value = text });
        }

        // Types a reason and presses Confirm
        public static void ConfirmWith<THost>(IRenderedComponent<THost> host, string reason)
            where THost : class, IComponent
        {
            Type(host, reason);
            Confirm(host).Click();
        }

        // The subtitle under the title: the finding's name, its repository and the project line
        public static string Subtitle<THost>(IRenderedComponent<THost> host)
            where THost : class, IComponent
        {
            return TextOf(host.Find("fluent-dialog.mark-false-positive [slot='title'] .subtitle"));
        }

        // Closes the dialog without saving, the way the person chose: Cancel, the Close button, or Escape
        public static void Dismiss<THost>(IRenderedComponent<THost> host, string how)
            where THost : class, IComponent
        {
            switch (how)
            {
                case "Cancel":
                    FooterButtons(host).Single(button => TextOf(button) == "Cancel").Click();
                    break;
                case "Close":
                    CloseButton(host).Click();
                    break;
                default:
                    // The browser closes a dialog element on Escape and tells the page with its two toggle events, which carry
                    // the dialog element's id
                    Toggle(host, DialogElement(host).Id!);
                    break;
            }
        }

        // The two toggle events the browser sends when an element with this id closes: the dialog, or a popover inside it
        public static void Toggle<THost>(IRenderedComponent<THost> host, string id)
            where THost : class, IComponent
        {
            DialogElement(host).TriggerEvent("ondialogbeforetoggle", new DialogToggleEventArgs { Id = id, Type = "beforetoggle", OldState = "open", NewState = "closed" });
            DialogElement(host).TriggerEvent("ondialogtoggle", new DialogToggleEventArgs { Id = id, Type = "toggle", OldState = "open", NewState = "closed" });
        }

        public static IElement DialogElement<THost>(IRenderedComponent<THost> host)
            where THost : class, IComponent
        {
            return host.Find("fluent-dialog.mark-false-positive");
        }

        public static IElement CloseButton<THost>(IRenderedComponent<THost> host)
            where THost : class, IComponent
        {
            return host.Find("fluent-dialog.mark-false-positive [slot='title-action'] fluent-button");
        }

        public static IReadOnlyList<IElement> FooterButtons<THost>(IRenderedComponent<THost> host)
            where THost : class, IComponent
        {
            return host.FindAll("fluent-dialog.mark-false-positive [slot='action'] fluent-button").ToList();
        }

        public static IElement Confirm<THost>(IRenderedComponent<THost> host)
            where THost : class, IComponent
        {
            return FooterButtons(host).Single(button => TextOf(button) == "Confirm");
        }

        // Text as a person reads it: entities decoded, runs of spaces and line breaks as one space
        public static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }

        // The dialog component: the host itself in the dialog's own tests, else the one the page draws
        private static MarkFalsePositiveDialog Dialog<THost>(IRenderedComponent<THost> host)
            where THost : class, IComponent
        {
            return host.Instance is MarkFalsePositiveDialog dialog ? dialog : host.FindComponent<MarkFalsePositiveDialog>().Instance;
        }
    }
}
