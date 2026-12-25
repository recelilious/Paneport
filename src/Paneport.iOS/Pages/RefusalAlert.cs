// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// Why a request was refused, as an alert over a page; never two at once.
internal sealed class RefusalAlert(UIViewController page, IRefusalSource model)
{
    private UIAlertController? _alert;
    private bool _shown;

    public void Show()
    {
        // iOS holds an alert back while the search field opens or closes, and shows it afterwards. So one that
        // was asked for counts as there until it was shown and is gone.
        var waitsOrShows = _alert is not null && (!_shown || _alert.PresentingViewController is not null);

        // A page that is not on the screen yet cannot present; it asks again when it has appeared.
        if (model.Refusal.Length == 0 || waitsOrShows || page.ViewIfLoaded?.Window?.RootViewController is not { } root)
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
        _shown = false;
        Presenting.Show(alert, root, () => _shown = true, () =>
        {
            if (ReferenceEquals(alert, _alert))
            {
                _alert = null;
                Show();
            }
        });
    }
}
