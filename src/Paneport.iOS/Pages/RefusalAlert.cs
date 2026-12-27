// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// Why a request was refused, as an alert over a page; never two at once.
internal sealed class RefusalAlert(UIViewController page, IRefusalSource model)
{
    private const long LookAgainNanoseconds = 100_000_000;

    private UIAlertController? _alert;
    private bool _shown;

    public void Show()
    {
        // iOS holds an alert back while a sheet or the search field comes or goes, and shows it afterwards. So
        // one that was asked for counts as there until it was shown and is gone.
        var waitsOrShows = _alert is not null && (!_shown || _alert.PresentingViewController is not null);

        // A page that is not on the screen yet cannot present; it asks again when it has appeared.
        if (model.Refusal.Length == 0 || waitsOrShows || page.ViewIfLoaded?.Window?.RootViewController is not { } root)
        {
            return;
        }

        var above = Presenting.Topmost(root);

        // An alert that still goes would take this one along.
        if (above.PresentedViewController is { IsBeingDismissed: true })
        {
            LookAgain();
            return;
        }

        var sentence = model.Refusal;
        var alert = UIAlertController.Create(model.RefusalTitle, sentence, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create(model.RefusalButton, UIAlertActionStyle.Default, _ =>
        {
            _alert = null;
            model.DismissRefusalCommand.Run(sentence);

            // A newer sentence that came while this one showed is still there, and nothing else asks for it.
            LookAgain();
        }));
        _alert = alert;
        _shown = false;
        above.PresentViewController(alert, true, () => _shown = true);
    }

    private void LookAgain() =>
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, LookAgainNanoseconds), Show);
}
