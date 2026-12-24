// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using UIKit;

namespace Paneport.IOS.Pages;

// Why a request was refused, as an alert over a page; never two at once.
internal sealed class RefusalAlert(UIViewController page)
{
    private UIAlertController? _alert;

    public void Show(string refusal, string title, string button, ICommand dismiss)
    {
        // A page that is not on the screen yet cannot present; it asks again when it has appeared.
        var showing = _alert is { PresentingViewController: not null };
        if (refusal.Length == 0 || showing || page.ViewIfLoaded?.Window is null)
        {
            return;
        }

        var alert = UIAlertController.Create(title, refusal, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create(button, UIAlertActionStyle.Default, _ =>
        {
            _alert = null;
            dismiss.Run();
        }));
        _alert = alert;
        Presenting.Topmost(page).PresentViewController(alert, true, null);
    }
}
