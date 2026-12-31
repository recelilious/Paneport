// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.IOS.Pages;

// A sheet of Apple's glass over a running game, which comes and goes.
internal abstract class OverGameSheet : UIView
{
    protected const int Radius = 34;

    private const double SecondsToOpen = 0.3;

    // How small it is as it begins to open.
    private const double Smaller = 0.9;

    // How dark the glass is, so that white texts can be read over a bright picture.
    private const float Darkness = 0.4f;

    private readonly UIGlassEffect _effect = DarkGlass();
    private readonly UIVisualEffectView _glass;
    private bool _isOpen;

    protected OverGameSheet(double growsFrom)
    {
        GrowsFrom = growsFrom;
        Hidden = true;
        TranslatesAutoresizingMaskIntoConstraints = false;

        // Glass must not be made transparent, so it comes and goes as an effect, and what stands on it fades.
        _glass = new UIVisualEffectView((UIVisualEffect?)null)
        {
            CornerConfiguration = UICornerConfiguration.CreateUniformCorners(UICornerRadius.CreateFixed(Radius)),
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _glass.ContentView.Alpha = 0;
        AddSubview(_glass);
        NSLayoutConstraint.ActivateConstraints(Fill(_glass, this));
    }

    // The point of its upper edge out of which it grows: 0 is the middle, 1 the right corner and -1 the left one.
    public double GrowsFrom { get; set; }

    protected UIView Content => _glass.ContentView;

    protected bool IsOpen => _isOpen;

    public virtual void Open()
    {
        _isOpen = true;
        UserInteractionEnabled = true;
        AccessibilityViewIsModal = true;
        if (Hidden)
        {
            Hidden = false;
            Superview?.LayoutIfNeeded();
            Transform = Small();
        }

        Change(() =>
        {
            _glass.Effect = _effect;
            Content.Alpha = 1;
            Transform = CGAffineTransform.MakeIdentity();
        });
    }

    // The game has the touches again at once, not only when the sheet is gone.
    public void Close()
    {
        _isOpen = false;
        UserInteractionEnabled = false;
        AccessibilityViewIsModal = false;
        Change(() =>
        {
            _glass.Effect = null;
            Content.Alpha = 0;
            Transform = Small();
        });
    }

    protected static NSLayoutConstraint[] Fill(UIView view, UIView ground) =>
    [
        view.TopAnchor.ConstraintEqualTo(ground.TopAnchor),
        view.BottomAnchor.ConstraintEqualTo(ground.BottomAnchor),
        view.LeadingAnchor.ConstraintEqualTo(ground.LeadingAnchor),
        view.TrailingAnchor.ConstraintEqualTo(ground.TrailingAnchor),
    ];

    // A touch on it is not one beside it while it moves, too.
    private void Change(Action change) => Animate(
        SecondsToOpen,
        0,
        0,
        0,
        UIViewAnimationOptions.AllowUserInteraction | UIViewAnimationOptions.BeginFromCurrentState,
        change,
        _ => Hidden = !_isOpen);

    private CGAffineTransform Small()
    {
        if (UIAccessibility.IsReduceMotionEnabled)
        {
            return CGAffineTransform.MakeIdentity();
        }

        var (width, height) = ((double)Bounds.Width, (double)Bounds.Height);
        var lost = (1 - Smaller) / 2;
        return new CGAffineTransform(
            (nfloat)Smaller,
            0,
            0,
            (nfloat)Smaller,
            (nfloat)(width * lost * GrowsFrom),
            (nfloat)(-height * lost));
    }

    private static UIGlassEffect DarkGlass()
    {
        var glass = UIGlassEffect.Create(UIGlassEffectStyle.Regular);
        glass.TintColor = UIColor.Black.ColorWithAlpha(Darkness);
        return glass;
    }
}
