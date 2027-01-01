// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A page that asks. The walk answers it as a tap on a button of the alert does, because it cannot tap one.
internal interface IAskingPage
{
    void Answer(bool yes);
}

// What a page asks, as an alert over it; never two at once.
internal sealed class QuestionAlert(UIViewController page, IQuestionSource model)
{
    private UIAlertController? _alert;
    private TitleQuestion? _asked;
    private bool _shown;

    // The look of the alert, where it is not the app's.
    public UIUserInterfaceStyle Look { get; init; }

    public void Show()
    {
        var question = model.Question;
        if (_alert is { } old)
        {
            // iOS may hold an alert back, so one that was asked for counts as there until it was shown.
            if (ReferenceEquals(question, _asked) && (!_shown || old.PresentingViewController is not null))
            {
                return;
            }

            // The next one can be presented only when this one is gone, and its dismissal asks again.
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

        // A page that is not on the screen yet cannot present; it asks again when it has appeared.
        if (question is null || page.ViewIfLoaded?.Window?.RootViewController is not { } root)
        {
            return;
        }

        var alert = UIAlertController.Create(question.Title, question.Text, UIAlertControllerStyle.Alert);
        alert.OverrideUserInterfaceStyle = Look;
        alert.AddAction(UIAlertAction.Create(question.NoText, UIAlertActionStyle.Cancel, _ => Answer(yes: false)));

        // In a column, iOS puts Cancel last and the others in the order in which they were added.
        if (question.First is not null)
        {
            alert.AddAction(
                UIAlertAction.Create(question.FirstText!, UIAlertActionStyle.Default, _ => AnswerFirst()));
        }

        if (question.Other is not null)
        {
            alert.AddAction(
                UIAlertAction.Create(question.OtherText!, UIAlertActionStyle.Default, _ => AnswerOther()));
        }

        var style = question.IsDestructive ? UIAlertActionStyle.Destructive : UIAlertActionStyle.Default;
        alert.AddAction(UIAlertAction.Create(question.YesText, style, _ => Answer(yes: true)));
        _alert = alert;
        _asked = question;
        _shown = false;
        Presenting.Topmost(root).PresentViewController(alert, true, () => _shown = true);
    }

    // What a tap on the button above the others does, where a question has one.
    public void AnswerFirst()
    {
        if (_asked?.First is { } first)
        {
            _alert = null;
            first.Run();
        }
    }

    // What a tap on the third button does, where a question has one.
    public void AnswerOther()
    {
        if (_asked?.Other is { } other)
        {
            _alert = null;
            other.Run();
        }
    }

    // What a tap on the other two buttons does. The walk calls these too, because it cannot tap them.
    public void Answer(bool yes)
    {
        if (_asked is { } question)
        {
            _alert = null;
            (yes ? question.Yes : question.No).Run();
        }
    }
}
