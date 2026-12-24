// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.NativePage;

// The menu over a running game, landscape only, over a drawn picture in place of the game.
internal sealed class GameMenuViewController : UIViewController
{
    public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations()
    {
        return UIInterfaceOrientationMask.Landscape;
    }

    public override bool PrefersStatusBarHidden() => true;

    public override bool PrefersHomeIndicatorAutoHidden => true;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var harbour = new HarbourView
        {
            Frame = View!.Bounds,
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
        };
        var panel = MenuPanel.Create();
        var buttons = FaceButtons.Create();
        View!.AddSubview(harbour);
        View!.AddSubview(panel);
        View!.AddSubview(buttons);

        var safe = View!.SafeAreaLayoutGuide;
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            panel.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor, 24),
            panel.CenterYAnchor.ConstraintEqualTo(View!.CenterYAnchor),
            panel.WidthAnchor.ConstraintEqualTo(340),
            buttons.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor, -24),
            buttons.CenterYAnchor.ConstraintEqualTo(View!.CenterYAnchor),
            buttons.WidthAnchor.ConstraintEqualTo(FaceButtons.Side),
            buttons.HeightAnchor.ConstraintEqualTo(FaceButtons.Side),
        });
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        View?.Window?.WindowScene?.RequestGeometryUpdate(
            new UIWindowSceneGeometryPreferencesIOS(UIInterfaceOrientationMask.Landscape), null);
        PageSignal.Appeared("menu", this);
    }
}
