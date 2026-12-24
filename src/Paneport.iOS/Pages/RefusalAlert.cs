// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// Why a request was refused, as an alert over a page; never two at once.
internal sealed class RefusalAlert(UIViewController page, IRefusalSource model)
{
    private static readonly TimeSpan s_pause = TimeSpan.FromMilliseconds(250);
    private UIAlertController? _alert;

    public void Show()
    {
        // A page that is not on the screen yet cannot present; it asks again when it has appeared.
        var showing = _alert is { PresentingViewController: not null };
        if (model.Refusal.Length == 0 || showing || page.ViewIfLoaded?.Window is null)
        {
            return;
        }

        var alert = UIAlertController.Create(model.RefusalTitle, model.Refusal, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create(model.RefusalButton, UIAlertActionStyle.Default, _ =>
        {
            _alert = null;
            model.DismissRefusalCommand.Run();
        }));
        _alert = alert;
        Presenting.Topmost(page).PresentViewController(alert, true, null);
        if (alert.PresentingViewController is null)
        {
            // iOS drops an alert that is asked for while the search field comes or goes.
            DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, s_pause), Show);
        }
    }
}
