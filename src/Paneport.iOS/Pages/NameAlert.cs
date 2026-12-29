// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The name that a page asks for, as an alert with a text field over it; never two at once.
internal sealed class NameAlert(UIViewController page, Func<NameQuestion?> asked)
{
    private const long LookAgainNanoseconds = 100_000_000;

    private UIAlertController? _alert;
    private NameQuestion? _asked;
    private bool _shown;

    // The look of the alert, where it is not the app's.
    public UIUserInterfaceStyle Look { get; init; }

    public void Show()
    {
        var question = asked();
        if (_alert is { } old)
        {
            // As for a question: one that was asked for counts as there until it was shown.
            if (ReferenceEquals(question, _asked) && (!_shown || old.PresentingViewController is not null))
            {
                return;
            }

            if (old.IsBeingDismissed)
            {
                return;
            }

            if (old.PresentingViewController is not null)
            {
                old.DismissViewController(true, () =>
                {
                    _alert = null;
                    Show();
                });
                return;
            }

            _alert = null;
        }

        if (question is null || page.ViewIfLoaded?.Window?.RootViewController is not { } root)
        {
            return;
        }

        var above = Presenting.Topmost(root);

        // An alert that still goes would take this one along.
        if (above.PresentedViewController is { IsBeingDismissed: true })
        {
            DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, LookAgainNanoseconds), Show);
            return;
        }

        var alert = UIAlertController.Create(question.Title, null, UIAlertControllerStyle.Alert);
        alert.OverrideUserInterfaceStyle = Look;
        UITextField? field = null;
        alert.AddTextField(made =>
        {
            field = made;
            made.Text = question.Text;
            made.AutocapitalizationType = UITextAutocapitalizationType.None;
            made.AutocorrectionType = UITextAutocorrectionType.No;
            made.SmartQuotesType = UITextSmartQuotesType.No;
            made.SmartDashesType = UITextSmartDashesType.No;
            if (question.MaxLength > 0)
            {
                made.EditingChanged += (sender, _) => Cut((UITextField)sender!, question.MaxLength);
            }
        });
        alert.AddAction(UIAlertAction.Create(question.CancelText, UIAlertActionStyle.Cancel, _ => Cancel()));
        var ok = UIAlertAction.Create(
            question.OkText, UIAlertActionStyle.Default, _ => Answer(field?.Text ?? question.Text));
        alert.AddAction(ok);

        // The return key takes the name.
        alert.PreferredAction = ok;
        _alert = alert;
        _asked = question;
        _shown = false;
        above.PresentViewController(alert, true, () =>
        {
            _shown = true;
            if (field is not null)
            {
                Select(field, question.Selected);
            }
        });
    }

    // What a tap on a button does. The walk calls these too, because it cannot tap them.
    public void Answer(string name)
    {
        if (_asked is { } question)
        {
            _alert = null;
            question.Ok.Execute(name);
        }
    }

    public void Cancel()
    {
        if (_asked is { } question)
        {
            _alert = null;
            question.Cancel.Run();
        }
    }

    // Not while an input method still composes, because its letters become fewer characters.
    private static void Cut(UITextField field, int length)
    {
        if (field.MarkedTextRange is null && field.Text is { } text && text.Length > length)
        {
            field.Text = text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
        }
    }

    private static void Select(UITextField field, int characters)
    {
        var start = field.BeginningOfDocument;
        if (field.GetPosition(start, characters) is { } end)
        {
            field.SelectedTextRange = field.GetTextRange(start, end);
        }
    }
}
