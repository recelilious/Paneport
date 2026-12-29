// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using CoreAnimation;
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
    private readonly GameControlsViewModel _model;
    private readonly TouchReporter _reporter;
    private readonly ControlTouches _touches;
    private readonly ModelFollower _follower;
    private ControlPreset _preset;
    private CGSize _screen;
    private Thickness _safeArea;
    private DrawnControl[] _drawn = [];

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
    }

    // What the walk looks at, because it cannot touch.
    public ControlTouches Touches => _touches;

    // Where the controls stand counts from the safe area of the screen, both in points.
    public void Fit(CGSize screen, Thickness safeArea)
    {
        if (screen != _screen || safeArea != _safeArea)
        {
            (_screen, _safeArea) = (screen, safeArea);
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
        _follower.Stop();
        _touches.Dispose();
        AtOnce(Clear);
    }

    // UIKit keeps the same object for a finger as long as it is down.
    private static long IdOf(UITouch touch) => (IntPtr)touch.Handle;

    private void Draw()
    {
        Hidden = !_model.AreShown;
        if (Hidden)
        {
            _touches.LetGo();
        }

        if (ReferenceEquals(_model.Preset, _preset))
        {
            return;
        }

        // Only how strong they are is another matter for the pictures.
        var stays = _model.Preset.Size == _preset.Size && ReferenceEquals(_model.Preset.Controls, _preset.Controls);
        _preset = _model.Preset;
        if (stays)
        {
            AtOnce(Strengthen);
        }
        else
        {
            Arrange();
        }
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
        AtOnce(() =>
        {
            Clear();
            _drawn = [.. _preset.Controls.Select((control, at) => DrawnControl.Of(control, places.All[at], _preset))];
            foreach (var drawn in _drawn)
            {
                Layer.AddSublayer(drawn.Layer);
            }

            Strengthen();
        });
    }

    private void Clear()
    {
        foreach (var drawn in _drawn)
        {
            drawn.Dispose();
        }

        _drawn = [];
    }

    private void Strengthen()
    {
        foreach (var drawn in _drawn)
        {
            drawn.SetStrength(_preset.Strength);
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
