// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using UIKit;

namespace Paneport.IOS.Pages;

// Lays the frame over the game's screen, and takes it away with everything on it while that screen shows
// (native-pages.md section 3). The controller below stays in the window all the time, because the view of the game
// has to be there when a page or a start asks for the screen's refresh rate and size.
internal sealed class FrameOverGame(UIViewController below, Func<FrameController> create)
{
    // How long to wait before it looks whether UIKit has done what it was asked for.
    private const long LookAgainNanoseconds = 100_000_000;

    private FrameController? _frame;
    private bool _isWanted;
    private bool _waits;

    // The one frame of this screen, or null before it showed.
    public FrameController? Frame => _frame;

    public void Show()
    {
        _isWanted = true;
        Follow();
    }

    public void Hide()
    {
        _isWanted = false;
        Follow();
    }

    // UIKit leaves out a request that comes while something moves, and says so only in its log. So this looks again
    // until the screen is as it should be.
    private void Follow()
    {
        // The screen asks again when it appears.
        if (below.ViewIfLoaded?.Window is null)
        {
            return;
        }

        var moves = _frame is { } frame && (frame.IsBeingPresented || frame.IsBeingDismissed);
        if (!moves)
        {
            var shows = _frame?.PresentingViewController is not null;
            if (shows == _isWanted)
            {
                return;
            }

            if (!_isWanted)
            {
                below.DismissViewController(false, null);
            }
            else if (below.PresentedViewController is null)
            {
                below.PresentViewController(_frame ??= create(), false, null);
            }
        }

        LookAgain();
    }

    private void LookAgain()
    {
        if (_waits)
        {
            return;
        }

        _waits = true;
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, LookAgainNanoseconds), () =>
        {
            _waits = false;
            Follow();
        });
    }
}
