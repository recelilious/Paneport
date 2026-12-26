// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Input;
using UIKit;

namespace Paneport.IOS.Pages;

// A controller as Windows would get it: iOS's own symbols for the buttons, filled while they are held, a dot for each
// stick and a bar for each trigger.
internal sealed class PadView : UIStackView
{
    private readonly PadSymbol[] _symbols;
    private readonly PadSymbol _leftTrigger = new("lt.button.roundedtop.horizontal");
    private readonly PadSymbol _rightTrigger = new("rt.button.roundedtop.horizontal");
    private readonly UIProgressView _leftBar = Bar();
    private readonly UIProgressView _rightBar = Bar();
    private readonly PadStick _leftStick = new();
    private readonly PadStick _rightStick = new();

    public PadView()
    {
        var view = new PadSymbol("rectangle.on.rectangle.circle", PadButtons.View);
        var menu = new PadSymbol("line.3.horizontal.circle", PadButtons.Menu);
        var leftShoulder = new PadSymbol("lb.button.roundedbottom.horizontal", PadButtons.LeftShoulder);
        var rightShoulder = new PadSymbol("rb.button.roundedbottom.horizontal", PadButtons.RightShoulder);
        var a = new PadSymbol("a.circle", PadButtons.A);
        var b = new PadSymbol("b.circle", PadButtons.B);
        var x = new PadSymbol("x.circle", PadButtons.X);
        var y = new PadSymbol("y.circle", PadButtons.Y);
        PadSymbol[] arms =
        [
            new(null, "dpad.up.filled", PadButtons.DPadUp),
            new(null, "dpad.down.filled", PadButtons.DPadDown),
            new(null, "dpad.left.filled", PadButtons.DPadLeft),
            new(null, "dpad.right.filled", PadButtons.DPadRight),
        ];
        _symbols = [view, menu, leftShoulder, rightShoulder, a, b, x, y, .. arms];

        Axis = UILayoutConstraintAxis.Vertical;
        Spacing = 16;
        AddArrangedSubview(new UIStackView([Pair(_leftTrigger, _leftBar), Pair(_rightBar, _rightTrigger)])
        {
            Distribution = UIStackViewDistribution.FillEqually,
            Spacing = 24,
        });
        AddArrangedSubview(Row([leftShoulder, view, menu, rightShoulder]));
        AddArrangedSubview(Row([_leftStick, new PadCross(arms), Diamond(y, x, b, a), _rightStick]));
    }

    public void Show(in PadState state)
    {
        foreach (var symbol in _symbols)
        {
            symbol.IsHeld = (state.Buttons & symbol.Button) != 0;
        }

        _leftTrigger.IsHeld = state.LeftTrigger > 0;
        _rightTrigger.IsHeld = state.RightTrigger > 0;
        _leftBar.Progress = (float)state.LeftTrigger / byte.MaxValue;
        _rightBar.Progress = (float)state.RightTrigger / byte.MaxValue;
        _leftStick.Show(state.LeftX, state.LeftY, (state.Buttons & PadButtons.LeftThumb) != 0);
        _rightStick.Show(state.RightX, state.RightY, (state.Buttons & PadButtons.RightThumb) != 0);
    }

    private static UIStackView Row(UIView[] views) => new(views)
    {
        Alignment = UIStackViewAlignment.Center,
        Distribution = UIStackViewDistribution.EqualSpacing,
    };

    private static UIStackView Pair(UIView left, UIView right) =>
        new([left, right]) { Alignment = UIStackViewAlignment.Center, Spacing = 8 };

    // The four buttons as they lie on a controller.
    private static UIStackView Diamond(PadSymbol top, PadSymbol left, PadSymbol right, PadSymbol bottom) =>
        new([top, new UIStackView([left, right]) { Spacing = PadSymbol.Side }, bottom])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Alignment = UIStackViewAlignment.Center,
        };

    private static UIProgressView Bar() => new(UIProgressViewStyle.Default) { ProgressTintColor = UIColor.Label };
}

// A button of a controller.
internal sealed class PadSymbol : UIImageView
{
    public const int Side = 30;

    private readonly UIImage? _idle;
    private readonly UIImage? _filled;
    private bool? _isHeld;

    public PadSymbol(string name, PadButtons button = PadButtons.None)
        : this(name, name + ".fill", button)
    {
    }

    public PadSymbol(string? idle, string held, PadButtons button, int side = Side)
    {
        Button = button;
        _idle = idle is null ? null : UIImage.GetSystemImage(idle);
        _filled = UIImage.GetSystemImage(held);
        LacksPicture = _filled is null || (idle is not null && _idle is null);
        ContentMode = UIViewContentMode.Center;
        PreferredSymbolConfiguration = UIImageSymbolConfiguration.Create(side * 0.8f);
        WidthAnchor.ConstraintGreaterThanOrEqualTo(side).Active = true;
        HeightAnchor.ConstraintEqualTo(side).Active = true;
        IsHeld = false;
    }

    public PadButtons Button { get; }

    // iOS has no symbol of this name, so the button could not be seen.
    public bool LacksPicture { get; }

    public bool IsHeld
    {
        set
        {
            if (value != _isHeld)
            {
                _isHeld = value;
                Image = value ? _filled : _idle;
                TintColor = value ? UIColor.Label : UIColor.SecondaryLabel;
            }
        }
    }
}

// The cross of a controller: its outline, and over it each arm that is held, so that two can be held at once.
internal sealed class PadCross : UIView
{
    private const int Side = 56;

    public PadCross(PadSymbol[] arms)
    {
        List<NSLayoutConstraint> places =
            [WidthAnchor.ConstraintEqualTo(Side), HeightAnchor.ConstraintEqualTo(Side)];
        foreach (var part in (PadSymbol[])[new("dpad"), .. arms])
        {
            part.PreferredSymbolConfiguration = UIImageSymbolConfiguration.Create(Side * 0.8f);
            part.TranslatesAutoresizingMaskIntoConstraints = false;
            AddSubview(part);
            places.Add(part.CenterXAnchor.ConstraintEqualTo(CenterXAnchor));
            places.Add(part.CenterYAnchor.ConstraintEqualTo(CenterYAnchor));
        }

        NSLayoutConstraint.ActivateConstraints([.. places]);
    }
}

// A stick: a dot in a ring. The ring fills while the stick is pressed.
internal sealed class PadStick : UIView
{
    private const int Side = 64;
    private const int DotSide = 22;

    private readonly UIImage? _open = Circle("circle", Side);
    private readonly UIImage? _filled = Circle("circle.fill", Side);
    private readonly UIImageView _ring;
    private readonly UIImageView _dot;

    public PadStick()
    {
        _ring = new UIImageView(_open);
        _dot = new UIImageView(Circle("circle.fill", DotSide)) { TintColor = UIColor.Label };
        AddSubviews(_ring, _dot);
        WidthAnchor.ConstraintEqualTo(Side).Active = true;
        HeightAnchor.ConstraintEqualTo(Side).Active = true;
    }

    public void Show(short x, short y, bool isPressed)
    {
        const double Reach = (Side - DotSide) / 2d;
        _ring.Image = isPressed ? _filled : _open;
        _ring.TintColor = isPressed ? UIColor.TertiaryLabel : UIColor.SecondaryLabel;

        // Up is positive for a stick and negative for a view.
        _dot.Transform = CGAffineTransform.MakeTranslation(
            (nfloat)(x * Reach / short.MaxValue), (nfloat)(-y * Reach / short.MaxValue));
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        foreach (var view in (UIImageView[])[_ring, _dot])
        {
            view.Bounds = new CGRect(CGPoint.Empty, view.Image?.Size ?? CGSize.Empty);
            view.Center = new CGPoint(Bounds.GetMidX(), Bounds.GetMidY());
        }
    }

    private static UIImage? Circle(string name, int side) =>
        UIImage.GetSystemImage(name, UIImageSymbolConfiguration.Create(side * 0.8f));
}
