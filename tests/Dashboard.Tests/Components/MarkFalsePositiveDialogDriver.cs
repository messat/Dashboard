using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Dashboard.Tests.Components
{
    // Works the Mark false positive dialog in Fluent's dialog provider as a person does, for the dialog's own tests and for
    // the pages that open it (Issue 5 design, decision 39)
    internal static class MarkFalsePositiveDialogDriver
    {
        // Whether the provider shows a dialog
        public static bool IsOpen(IRenderedComponent<FluentDialogProvider> provider)
        {
            return provider.FindAll("fluent-dialog").Count == 1;
        }

        // Types into the reason as the browser reports it: Fluent's immediate input raises its own event with the text
        public static void Type(IRenderedComponent<FluentDialogProvider> provider, string text)
        {
            provider.Find("fluent-textarea").TriggerEvent("ontextimmediate", new ChangeEventArgs { Value = text });
        }

        // Types a reason and presses Confirm
        public static void ConfirmWith(IRenderedComponent<FluentDialogProvider> provider, string reason)
        {
            Type(provider, reason);
            Confirm(provider).Click();
        }

        // The subtitle under the title: the finding's name, its repository and the project line
        public static string Subtitle(IRenderedComponent<FluentDialogProvider> provider)
        {
            return TextOf(provider.Find("[slot='title'] .subtitle"));
        }

        // Closes the dialog without saving, the way the person chose: Cancel, the Close button, or Escape
        public static void Dismiss(IRenderedComponent<FluentDialogProvider> provider, string how)
        {
            switch (how)
            {
                case "Cancel":
                    FooterButtons(provider).Single(button => TextOf(button) == "Cancel").Click();
                    break;
                case "Close":
                    CloseButton(provider).Click();
                    break;
                default:
                    // The browser closes a dialog element on Escape and tells the page with its two toggle events: Fluent
                    // answers the caller as cancelled on the first, and takes the dialog away on the second
                    IElement dialog = provider.Find("fluent-dialog");
                    string id = dialog.Id!;
                    dialog.TriggerEvent("ondialogbeforetoggle", new DialogToggleEventArgs { Id = id, Type = "beforetoggle", OldState = "open", NewState = "closed" });
                    provider.Find("fluent-dialog").TriggerEvent("ondialogtoggle", new DialogToggleEventArgs { Id = id, Type = "toggle", OldState = "open", NewState = "closed" });
                    break;
            }
        }

        public static IElement CloseButton(IRenderedComponent<FluentDialogProvider> provider)
        {
            return provider.Find("[slot='title-action'] fluent-button");
        }

        public static IReadOnlyList<IElement> FooterButtons(IRenderedComponent<FluentDialogProvider> provider)
        {
            return provider.FindAll("[slot='action'] fluent-button").ToList();
        }

        public static IElement Confirm(IRenderedComponent<FluentDialogProvider> provider)
        {
            return FooterButtons(provider).Single(button => TextOf(button) == "Confirm");
        }

        // Text as a person reads it: entities decoded, runs of spaces and line breaks as one space
        public static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
