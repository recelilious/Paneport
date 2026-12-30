// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Input;
using UIKit;

namespace Paneport.IOS.Pages;

// The keys of the app's own keyboard: over a game, where they type, and on the panel of the controls, where a tap
// chooses one (input.md section 7.1). They are one picture, drawn once for its size, and a key that is down has a
// light over it.
//
// Over a running game no code of ours runs while UIKit lays it out (OverGameView). So its owner says how large a key
// is, and its layers have no delegate.
internal sealed class BoardView : UIView, IUIAccessibilityContainer
{
    // What is free between two keys.
    private const double Gap = 4;
    private const double StrengthOfALight = 0.36;

    private readonly Action<long, BoardKey> _began;
    private readonly Action<long, bool> _ended;
    private readonly Func<BoardKey, BoardKeyState> _stateOf;
    private readonly Func<UITouch, bool>? _isDropped;
    private readonly string? _locked;
    private readonly CALayer _picture = new();
    private readonly Dictionary<BoardKey, CALayer> _lights = [];
    private readonly NSLayoutConstraint _width;
    private readonly NSLayoutConstraint _height;
    private IReadOnlyList<BoardKey> _keys = [];
    private Dictionary<BoardKey, KeyElement> _elements = [];
    private (double Width, double Height) _unit;

    // The one is told of a finger and the key on which it began, the other of a finger that left, and whether iOS
    // took it away. UIKit keeps the same object for a finger as long as it is down. The word is what VoiceOver says of
    // a locked key, where that is more than the one that is chosen.
    public BoardView(
        Action<long, BoardKey> began,
        Action<long, bool> ended,
        Func<BoardKey, BoardKeyState> stateOf,
        Func<UITouch, bool>? isDropped = null,
        string? locked = null)
    {
        (_began, _ended, _stateOf, _isDropped, _locked) = (began, ended, stateOf, isDropped, locked);
        MultipleTouchEnabled = true;
        TranslatesAutoresizingMaskIntoConstraints = false;
        Layer.AddSublayer(_picture);
        _width = WidthAnchor.ConstraintEqualTo(0);
        _height = HeightAnchor.ConstraintEqualTo(0);
        NSLayoutConstraint.ActivateConstraints([_width, _height]);
    }

    public IReadOnlyList<BoardKey> Keys => _keys;

    // What VoiceOver says of a key besides its name, for the walk.
    public (bool IsSelected, string? Word) SaidOf(BoardKey key) =>
        ((_elements[key].AccessibilityTraits & (ulong)UIAccessibilityTrait.Selected) != 0,
            _elements[key].AccessibilityValue);

    // The keys, and how wide and high the place of a letter is in points.
    public void Show(IReadOnlyList<BoardKey> keys, double unitWidth, double unitHeight)
    {
        if (ReferenceEquals(keys, _keys) && (unitWidth, unitHeight) == _unit)
        {
            return;
        }

        (_keys, _unit) = (keys, (unitWidth, unitHeight));
        var rows = keys.Count == 0 ? 0 : keys.Max(key => key.Y + key.Height);
        var (width, height) = (KeyboardLayout.Columns * unitWidth, rows * unitHeight);
        (_width.Constant, _height.Constant) = ((nfloat)width, (nfloat)height);
        AtOnce(() =>
        {
            foreach (var light in _lights.Values)
            {
                light.RemoveFromSuperLayer();
                light.Dispose();
            }

            _lights.Clear();
            var image = ControlPictures.Keys(keys.Select(key => (key, PlaceOf(key))), width, height);
            _picture.Contents = image.CGImage;
            _picture.ContentsScale = image.CurrentScale;
            _picture.Bounds = new CGRect(CGPoint.Empty, image.Size);
            _picture.Position = new CGPoint(width / 2, height / 2);
        });
        _elements = keys.ToDictionary(
            key => key, key => new KeyElement(this, key) { AccessibilityFrameInContainerSpace = PlaceOf(key) });
        this.SetAccessibilityElements(NSArray.FromNSObjects([.. keys.Select(key => _elements[key])]));
        Light();
    }

    // Lights the keys that are down, and rings those that stay down.
    public void Light() => AtOnce(() =>
    {
        foreach (var key in _keys)
        {
            var state = _stateOf(key);
            if (!_lights.TryGetValue(key, out var light))
            {
                if (state == BoardKeyState.Up)
                {
                    continue;
                }

                using var white = UIColor.FromWhiteAlpha(1, (nfloat)StrengthOfALight);
                light = new CALayer
                {
                    Frame = PlaceOf(key),
                    CornerRadius = (nfloat)ControlPictures.CornerOfAKey(_unit.Height - Gap),
                    BackgroundColor = white.CGColor,
                    BorderColor = UIColor.White.CGColor,
                };
                _lights.Add(key, light);
                Layer.AddSublayer(light);
            }

            light.Hidden = state == BoardKeyState.Up;
            light.BorderWidth = state == BoardKeyState.Locked ? 2 : 0;
            _elements[key].Say(state != BoardKeyState.Up, state == BoardKeyState.Locked ? _locked : null);
        }
    });

    public override bool PointInside(CGPoint point, UIEvent? uievent) => KeyAt(point) is not null;

    // No base implementation is called, which would send the touch on to the views behind.
    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            if (_isDropped?.Invoke(touch) != true && KeyAt(touch.LocationInView(this)) is { } key)
            {
                _began(IdOf(touch), key);
            }
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            _ended(IdOf(touch), false);
        }
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        foreach (var touch in touches.ToArray<UITouch>())
        {
            _ended(IdOf(touch), true);
        }
    }

    private static long IdOf(UITouch touch) => (IntPtr)touch.Handle;

    private BoardKey? KeyAt(CGPoint point) => _unit.Width <= 0 || _unit.Height <= 0 ? null
        : KeyboardLayout.KeyAt(_keys, (double)point.X / _unit.Width, (double)point.Y / _unit.Height);

    private CGRect PlaceOf(BoardKey key) => new(
        (key.X * _unit.Width) + (Gap / 2),
        (key.Y * _unit.Height) + (Gap / 2),
        (key.Width * _unit.Width) - Gap,
        (key.Height * _unit.Height) - Gap);

    // Without the animation that a layer makes of each change by itself.
    private static void AtOnce(Action change)
    {
        CATransaction.Begin();
        CATransaction.DisableActions = true;
        change();
        CATransaction.Commit();
    }

    // A key for VoiceOver, whose double tap presses it. It finds the view through UIKit, which must not be held twice.
    private sealed class KeyElement : UIAccessibilityElement
    {
        private const long Finger = -1;
        private readonly BoardKey _key;

        public KeyElement(BoardView view, BoardKey key)
            : base(view)
        {
            _key = key;
            AccessibilityLabel = key.Name;
            AccessibilityTraits = (ulong)UIAccessibilityTrait.KeyboardKey;
        }

        // What the light on the key shows.
        public void Say(bool isSelected, string? word)
        {
            AccessibilityTraits = (ulong)(isSelected
                ? UIAccessibilityTrait.KeyboardKey | UIAccessibilityTrait.Selected
                : UIAccessibilityTrait.KeyboardKey);
            AccessibilityValue = word;
        }

        // The binding of an element has no method for it, so this one takes UIKit's name.
        [Export("accessibilityActivate")]
        public bool Activate()
        {
            if (AccessibilityContainer is not BoardView view)
            {
                return false;
            }

            view._began(Finger, _key);
            view._ended(Finger, false);
            return true;
        }
    }
}
