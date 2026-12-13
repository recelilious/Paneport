// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Input;
using UIKit;

namespace Paneport.IOS;

// Gives each touch a number of its own and reports it to one observer (game-view-and-overlay.md
// section 7). Both views share one instance. With no observer it keeps no state and does nothing.
// All members run on the main thread.
internal sealed class TouchReporter
{
    private readonly Dictionary<IntPtr, long> _ids = [];
    private readonly List<IntPtr> _ended = [];
    private ITouchObserver? _observer;
    private long _next;

    // Setting or clearing the observer forgets the touches in flight: a touch whose beginning the
    // new observer did not see is ignored, as the ledger ignores it too.
    public ITouchObserver? Observer
    {
        get => _observer;
        set
        {
            _observer = value;
            _ids.Clear();
            _ended.Clear();
        }
    }

    // True while a mouse is connected and a game takes the touches: iOS then also makes touches of the mouse
    // itself (UITouchType.IndirectPointer), which GCMouse reports a second time, so they are dropped
    // (docs/design/input.md section 7). The gate page leaves it false and keeps every touch.
    public bool DropsIndirectPointer { get; set; }

    // Reports the touches of one UIKit event. The positions are in the reference view's
    // coordinates, which is the root view that both views fill.
    public void Report(
        NSSet touches,
        UIEvent? evt,
        TouchOwner owner,
        UIView reference,
        Func<CGPoint, bool>? belongsToGameView)
    {
        var observer = _observer;
        if (observer is null)
        {
            return;
        }

        foreach (var touch in touches.ToArray<UITouch>())
        {
            if (DropsIndirectPointer && touch.Type == UITouchType.IndirectPointer)
            {
                continue;
            }

            IntPtr key = touch.Handle;
            var uiPhase = touch.Phase;
            long id;
            if (uiPhase == UITouchPhase.Began)
            {
                id = ++_next;
                _ids[key] = id;
            }
            else if (!_ids.TryGetValue(key, out id))
            {
                continue;
            }

            TouchPhase phase;
            switch (uiPhase)
            {
                case UITouchPhase.Began:
                    phase = TouchPhase.Began;
                    break;
                case UITouchPhase.Ended:
                    phase = TouchPhase.Ended;
                    _ended.Add(key);
                    break;
                case UITouchPhase.Cancelled:
                    phase = TouchPhase.Cancelled;
                    _ended.Add(key);
                    break;
                default:
                    phase = TouchPhase.Moved;
                    break;
            }

            var location = touch.LocationInView(reference);
            var belongs = phase == TouchPhase.Began && belongsToGameView is not null && belongsToGameView(location);
            var sample = new TouchSample(id, owner, phase, (double)location.X, (double)location.Y, touch.Timestamp, belongs);
            observer.OnTouch(in sample);
        }

        // A touch that ends in this event is still in AllTouches, so the ids are listed before
        // the ended ones are forgotten.
        if (evt?.AllTouches is { } all)
        {
            var open = new List<long>();
            foreach (var item in all)
            {
                IntPtr key = item.Handle;
                if (_ids.TryGetValue(key, out var id))
                {
                    open.Add(id);
                }
            }

            observer.OnOpenTouches(open);
        }

        foreach (var key in _ended)
        {
            _ids.Remove(key);
        }

        _ended.Clear();
    }
}
