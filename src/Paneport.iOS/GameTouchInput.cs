// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.IOS;

// The observer that feeds the game view's touches to TouchToMouse while a game shows (docs/design/
// input.md section 9). While the menu is open the router is blocked and the menu covers the screen, so
// the touches that are still in flight are dropped from TouchToMouse, which has no button held for
// them afterwards. What a finger does is the router's, which the preset of the controls says. Main thread. Not yet
// verified on device.
internal sealed class GameTouchInput : ITouchObserver
{
    private readonly GameInputRouter _router;
    private readonly TouchToMouse _touches;
    private bool _wasBlocked;

    public GameTouchInput(
        GameInputRouter router,
        PadRect view,
        PadRect picture,
        Func<TimeSpan, Action, IDisposable> runLater)
    {
        _router = router;
        _touches = new TouchToMouse(router, view, picture, router.TouchMouse, TimeProvider.System, runLater);
    }

    public void SetPicture(PadRect view, PadRect picture) => _touches.SetPicture(view, picture);

    public void ReleaseAll() => _touches.ReleaseAll();

    // Called when the menu may have opened or closed, so that a touch that began before the menu
    // does not stay held in the converter while nothing else touches the screen, and another way of the touches counts at once.
    public void CheckBlocked() => IsBlocked();

    public void OnTouch(in TouchSample sample)
    {
        if (!IsBlocked())
        {
            _touches.OnTouch(in sample);
        }
    }

    public void OnOpenTouches(IReadOnlyCollection<long> ids)
    {
        if (!IsBlocked())
        {
            _touches.OnOpenTouches(ids);
        }
    }

    private bool IsBlocked()
    {
        var blocked = _router.IsBlocked;
        if (blocked && !_wasBlocked)
        {
            _touches.ReleaseAll();
        }

        _wasBlocked = blocked;
        _touches.Mouse = _router.TouchMouse;
        return blocked;
    }
}
