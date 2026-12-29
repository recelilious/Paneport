// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using CoreAnimation;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The on-screen controls of a title over its picture, in the look of the control presets (control-presets.md section
// 10). It takes the touches that are on a control, and every other touch goes on to the game.
//
// As with everything over a running game, no code of ours runs while UIKit lays it out (OverGameView). So whoever
// shows it says how large the screen is, and its layers have no delegate.
internal sealed class GameControlsView : UIView
{
    // While they are adjusted, one that is not seen in the game can be found all the same.
    private const int LeastWhileAdjusting = 20;

    // How long a size rests before the controls are drawn in it.
    private const long RestNanoseconds = 150_000_000;

    private readonly GameControlsViewModel _model;
    private readonly TouchReporter _reporter;
    private readonly ControlTouches _touches;
    private readonly ModelFollower _follower;
    private ControlPreset _preset;
    private CGSize _screen;
    private Thickness _safeArea;
    private DrawnControl[] _drawn = [];
    private bool _isAdjusting;
    private bool _isStretched;
    private int _round;

    public GameControlsView(GameControlsViewModel model, GameInputRouter router, TouchReporter reporter)
    {
        _model = model;
        _reporter = reporter;
        _preset = model.Preset;
        MultipleTouchEnabled = true;
        _touches = new ControlTouches(router, Places(), TimeProvider.System, DeviceGameInput.RunLater);
        _touches.ControlsChanged += OnControlsChanged;
        _touches.AppAsked += (_, asked) => model.Ask(asked.Control);
        _follower = new ModelFollower(Draw);
        _follower.Start(model);
        model.Editor.Controls.Changed += OnEdited;
    }

    // What the walk looks at, because it cannot touch.
    public ControlTouches Touches => _touches;

    // Where the controls stand counts from the safe area of the screen, both in points.
    public void Fit(CGSize screen, Thickness safeArea)
    {
        if (screen != _screen || safeArea != _safeArea)
        {
            (_screen, _safeArea) = (screen, safeArea);
            _model.Editor.Controls.Fit(
                (double)screen.Width,
                (double)screen.Height,
                safeArea.Left,
                safeArea.Top,
                safeArea.Right,
                safeArea.Bottom);
            Arrange();
        }
    }

    public override bool PointInside(CGPoint point, UIEvent? uievent) =>
        _touches.IsOnControl((double)point.X, (double)point.Y);

    // No base implementation is called, which would send the touch on to the views behind.
    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            // iOS makes a touch of a click too, which reaches the game as that of the mouse (input.md section 7).
            if (!_reporter.DropsIndirectPointer || touch.Type != UITouchType.IndirectPointer)
            {
                var place = touch.LocationInView(this);
                _ = _touches.Began(IdOf(touch), (double)place.X, (double)place.Y);
            }
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            var place = touch.LocationInView(this);
            _touches.Moved(IdOf(touch), (double)place.X, (double)place.Y);
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            _touches.Ended(IdOf(touch));
        }
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            _touches.Cancelled(IdOf(touch));
        }
    }

    // The game is over, and its model with it.
    public void Leave()
    {
        _model.Editor.Controls.Changed -= OnEdited;
        _follower.Stop();
        _touches.Dispose();
        AtOnce(() => GiveBack(_drawn));
        _drawn = [];
        _round++;
    }

    // UIKit keeps the same object for a finger as long as it is down.
    private static long IdOf(UITouch touch) => (IntPtr)touch.Handle;

    // A control that a finger drags stays under it, so this does not wait for the follower.
    private void OnEdited(object? sender, EventArgs e) => Draw();

    private void Draw()
    {
        Hidden = !_model.AreShown;
        if (Hidden)
        {
            _touches.LetGo();
        }

        if (ReferenceEquals(_model.Preset, _preset) && _model.IsAdjusting == _isAdjusting)
        {
            return;
        }

        (_preset, _isAdjusting) = (_model.Preset, _model.IsAdjusting);
        Arrange();
    }

    private ControlPlaces Places() => new(
        _preset,
        (double)_screen.Width,
        (double)_screen.Height,
        _safeArea.Left,
        _safeArea.Top,
        _safeArea.Right,
        _safeArea.Bottom);

    private void Arrange()
    {
        var places = Places();
        _touches.Show(places);
        Draw(places, canStretch: _isAdjusting);

        // To draw all of them takes longer than a frame. So a finger on the slider stretches them, and they are drawn
        // once the size has rested.
        var round = ++_round;
        if (_isStretched)
        {
            DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, RestNanoseconds), () =>
            {
                if (round == _round)
                {
                    Draw(Places(), canStretch: false);
                }
            });
        }
    }

    private void Draw(ControlPlaces places, bool canStretch)
    {
        _isStretched = false;
        AtOnce(() =>
        {
            var (before, old) = (_drawn, _drawn.ToList());
            _drawn = [.. _preset.Controls.Select((control, at) => DrawnFor(control, places.All[at], old, canStretch))];
            GiveBack(old);
            var stay = _drawn.SequenceEqual(before);
            foreach (var drawn in _drawn)
            {
                if (!stay)
                {
                    // In the order of the preset, where a later one lies above an earlier one.
                    Layer.AddSublayer(drawn.Layer);
                }

                drawn.SetStrength(_preset.Strength, _isAdjusting ? LeastWhileAdjusting : 0);
            }
        });
    }

    // A control that only stands elsewhere keeps its pictures, so that dragging one draws nothing.
    private DrawnControl DrawnFor(PresetControl control, ControlPlace place, List<DrawnControl> old, bool canStretch)
    {
        var look = ControlLook.Of(control, _preset);
        var same = old.Find(drawn => drawn.Fits(control, look) && drawn.HasTheSizeOf(place));
        if (same is null && canStretch)
        {
            same = old.Find(drawn => drawn.Fits(control, look));
            _isStretched |= same is not null;
        }

        if (same is null)
        {
            return DrawnControl.Of(control, place, _preset);
        }

        old.Remove(same);
        same.Take(control, place);
        return same;
    }

    private static void GiveBack(IEnumerable<DrawnControl> drawn)
    {
        foreach (var one in drawn)
        {
            one.Dispose();
        }
    }

    private void OnControlsChanged(object? sender, ControlsChangedEventArgs e) => AtOnce(() =>
    {
        foreach (var at in e.Controls)
        {
            _drawn[at].Show(_touches.ShownBy(at));
        }
    });

    // Without the animation that a layer makes of each change by itself.
    private static void AtOnce(Action change)
    {
        CATransaction.Begin();
        CATransaction.DisableActions = true;
        change();
        CATransaction.Commit();
    }
}
