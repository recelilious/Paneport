// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Media.Immutable;
using CoreGraphics;
using Foundation;
using Paneport.Core.Input;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.UI.Input;
using UIKit;

namespace Paneport.IOS.Pages;

// What UIKit draws over a running game: the on-screen controls, the button of the menu, the menu, the panel of the
// controls, the numbers with the notices, and what happens while the game starts or ends (native-pages.md section 26).
//
// No code of ours runs as UIKit lays these views out, because a layout pass could come on a thread of the guest
// (game-view-and-overlay.md section 3). So constraints place everything, and nothing here overrides a layout or a
// drawing, makes a color as it is asked for, or gives a button a handler for its look.
internal sealed class OverGameView : UIView
{
    private const int WidthOfASheet = 384;
    private const int BesideTheMenu = 12;

    private static readonly UIColor s_fill = Of(PadPalette.Plain.Fill);

    // Beside the open menu the texts can stand over on-screen controls, which must not shine through them.
    private static readonly UIColor s_fillBesideTheMenu = s_fill.ColorWithAlpha(0.9f);

    private readonly GameOverlayViewModel _model;
    private readonly ModelFollower _follower;
    private readonly ModelFollower _panelFollower;
    private readonly GameControlsView _controls;
    private readonly UIButton _button;
    private readonly UIControl _beside = new() { Hidden = true, TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly GameMenuPanel _menu;
    private readonly ControlsPanel _panel;
    private readonly UIView _top = Dark(12);
    private readonly UILabel _notice = Styles.Text(UIFontTextStyle.Subheadline, UIColor.White, UITextAlignment.Center);
    private readonly UILabel _keyboardNotice =
        Styles.Text(UIFontTextStyle.Subheadline, UIColor.White, UITextAlignment.Center);

    private readonly UILabel _numbers = Numbers();
    private readonly UIView _middle = Dark(20);
    private readonly UILabel _status = Styles.Text(UIFontTextStyle.Body, UIColor.White, UITextAlignment.Center);
    private readonly NSLayoutConstraint _allFree;
    private readonly NSLayoutConstraint _freeOfTheMenu;
    private readonly NSLayoutConstraint _panelAtTheTop;
    private readonly NSLayoutConstraint _panelBelowTheTexts;
    private bool _isOpen;
    private bool _isAdjusting;

    public OverGameView(GameOverlayViewModel model, RootViewController screen, GameInputRouter router)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _panelFollower = new ModelFollower(Draw);
        _controls = new GameControlsView(model.Controls, router, screen.TouchReporter)
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _menu = new GameMenuPanel(model.Menu, screen);
        _panel = new ControlsPanel(model.Controls);
        _button = MenuButton(model);
        _beside.TouchUpInside += (_, _) => model.Menu.Resume.Command.Run();
        OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark;

        // The sizes of the texts stop where they would cover the game.
        _top.MaximumContentSizeCategory = UIContentSizeCategory.AccessibilityMedium;
        _middle.MaximumContentSizeCategory = UIContentSizeCategory.AccessibilityMedium;
        Put(new UIStackView([_notice, _keyboardNotice, _numbers]) { Spacing = 4 }, _top, 12, 6);
        var sign = new UIActivityIndicatorView(UIActivityIndicatorViewStyle.Medium) { Color = UIColor.White };
        sign.StartAnimating();
        var status = new UIStackView([sign, _status]) { Alignment = UIStackViewAlignment.Center, Spacing = 10 };
        Put(status, _middle, 20, 16);
        AddSubviews(_controls, _top, _middle, _button, _beside, _menu, _panel);

        // What the menu leaves free, where the texts stand meanwhile.
        var safe = SafeAreaLayoutGuide;
        var free = new UILayoutGuide();
        AddLayoutGuide(free);
        _allFree = free.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor);
        _freeOfTheMenu = free.TrailingAnchor.ConstraintEqualTo(_menu.LeadingAnchor, -BesideTheMenu);

        // As far to the right as OverGamePlaces allows, RightOf for the button and RightOfTheMenu for the menu.
        var right = _button.TrailingAnchor.ConstraintEqualTo(TrailingAnchor);
        var rightOfTheMenu = _menu.TrailingAnchor.ConstraintEqualTo(TrailingAnchor);
        right.Priority = (float)UILayoutPriority.DefaultLow;
        rightOfTheMenu.Priority = (float)UILayoutPriority.DefaultLow;
        const float Edge = (float)OverGamePlaces.Edge;
        _panelAtTheTop = _panel.TopAnchor.ConstraintEqualTo(safe.TopAnchor, Edge);
        _panelBelowTheTexts = _panel.TopAnchor.ConstraintEqualTo(_top.BottomAnchor, Edge);
        NSLayoutConstraint.ActivateConstraints(
        [
            _button.TopAnchor.ConstraintEqualTo(safe.TopAnchor, Edge),
            _button.TrailingAnchor.ConstraintLessThanOrEqualTo(safe.TrailingAnchor, -Edge),
            _button.TrailingAnchor.ConstraintLessThanOrEqualTo(TrailingAnchor, -(float)OverGamePlaces.LeastRight),
            right,
            _button.WidthAnchor.ConstraintEqualTo((float)OverGamePlaces.ButtonWidth),
            _button.HeightAnchor.ConstraintEqualTo((float)OverGamePlaces.ButtonHeight),

            .. Fill(_controls),
            .. Fill(_beside),

            _menu.TopAnchor.ConstraintEqualTo(_button.TopAnchor),
            _menu.TrailingAnchor.ConstraintLessThanOrEqualTo(safe.TrailingAnchor),
            _menu.TrailingAnchor.ConstraintLessThanOrEqualTo(
                TrailingAnchor, -(float)OverGamePlaces.LeastRightOfTheMenu),
            rightOfTheMenu,
            _menu.LeadingAnchor.ConstraintGreaterThanOrEqualTo(safe.LeadingAnchor, Edge),
            _menu.WidthAnchor.ConstraintEqualTo(WidthOfASheet).Yielding(),
            _menu.BottomAnchor.ConstraintLessThanOrEqualTo(KeyboardLayoutGuide.TopAnchor, -Edge),

            _panelAtTheTop,
            _panel.CenterXAnchor.ConstraintEqualTo(safe.CenterXAnchor),
            _panel.WidthAnchor.ConstraintEqualTo(WidthOfASheet).Yielding(),
            _panel.WidthAnchor.ConstraintLessThanOrEqualTo(safe.WidthAnchor, 1, -2 * Edge),

            free.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor),
            _allFree,
            _top.TopAnchor.ConstraintEqualTo(safe.TopAnchor, Edge),
            _top.CenterXAnchor.ConstraintEqualTo(free.CenterXAnchor),
            _top.WidthAnchor.ConstraintLessThanOrEqualTo(free.WidthAnchor),
            _top.WidthAnchor.ConstraintLessThanOrEqualTo(safe.WidthAnchor, (float)OverGamePlaces.ShareOfTheTexts, 0),

            _middle.CenterXAnchor.ConstraintEqualTo(CenterXAnchor),
            _middle.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
            _middle.WidthAnchor.ConstraintLessThanOrEqualTo(
                safe.WidthAnchor, (float)OverGamePlaces.ShareOfTheTexts, 0),
        ]);
        _follower.Start(model);
        _panelFollower.Start(model.Controls);
    }

    // What the walk looks at and works, because it cannot tap.
    public GameOverlayViewModel Model => _model;

    public GameControlsView Controls => _controls;

    public ControlsPanel Panel => _panel;

    public UIButton Button => _button;

    public UIControl Beside => _beside;

    public GameMenuPanel Menu => _menu;

    // What is on no control is the game's, until the menu is open and what lies behind it takes every touch.
    public override UIView? HitTest(CGPoint point, UIEvent? uievent)
    {
        var hit = base.HitTest(point, uievent);
        return ReferenceEquals(hit, this) ? null : hit;
    }

    // VoiceOver's gesture for the way back.
    public override bool AccessibilityPerformEscape()
    {
        if (_model.IsMenuOpen)
        {
            _model.Menu.Resume.Command.Run();
            return true;
        }

        if (_model.Controls.IsAdjusting)
        {
            _model.Controls.Done.Command.Run();
            return true;
        }

        return false;
    }

    // The game is over, and its model with it.
    public void Leave()
    {
        _follower.Stop();
        _panelFollower.Stop();
        _controls.Leave();
        _panel.Leave();
        _menu.Leave();
    }

    private void Draw()
    {
        _button.Hidden = !_model.IsRunning || _model.IsMenuOpen || _model.Controls.IsAdjusting;
        Say(_notice, _model.NoticeText);
        Say(_keyboardNotice, _model.KeyboardNoticeText);
        Say(_status, _model.StatusText);
        Show(_numbers, _model.HudText);
        _numbers.TextAlignment = _model.HudText.Contains('\n', StringComparison.Ordinal)
            ? UITextAlignment.Natural
            : UITextAlignment.Center;
        _top.Hidden = !_model.IsTopPanelShown;
        _middle.Hidden = _model.StatusText.Length == 0;
        if (_model.IsMenuOpen != _isOpen)
        {
            _isOpen = _model.IsMenuOpen;
            Turn();
        }

        if (_model.Controls.IsAdjusting != _isAdjusting)
        {
            _isAdjusting = _model.Controls.IsAdjusting;
            TurnThePanel();
        }

        (_top.Hidden ? _panelBelowTheTexts : _panelAtTheTop).Active = false;
        (_top.Hidden ? _panelAtTheTop : _panelBelowTheTexts).Active = true;
    }

    private void Turn()
    {
        _beside.Hidden = !_isOpen;
        _top.BackgroundColor = _isOpen ? s_fillBesideTheMenu : s_fill;
        (_isOpen ? _allFree : _freeOfTheMenu).Active = false;
        (_isOpen ? _freeOfTheMenu : _allFree).Active = true;
        if (_isOpen)
        {
            _menu.Open();
        }
        else
        {
            _menu.Close();
        }

        UIAccessibility.PostNotification(
            UIAccessibilityPostNotification.ScreenChanged, _isOpen ? _menu : _button);
    }

    private void TurnThePanel()
    {
        if (_isAdjusting)
        {
            _panel.Open();
        }
        else
        {
            _panel.Close();
        }

        UIAccessibility.PostNotification(
            UIAccessibilityPostNotification.ScreenChanged, _isAdjusting ? _panel : _button);
    }

    private NSLayoutConstraint[] Fill(UIView view) =>
    [
        view.TopAnchor.ConstraintEqualTo(TopAnchor),
        view.BottomAnchor.ConstraintEqualTo(BottomAnchor),
        view.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
        view.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
    ];

    // VoiceOver says a new text at once, because the player's finger is on the game.
    private static void Say(UILabel label, string text)
    {
        var isNew = text.Length > 0 && text != label.Text;
        Show(label, text);
        if (isNew)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
        }
    }

    private static void Show(UILabel label, string text)
    {
        label.Text = text;
        label.Hidden = text.Length == 0;
    }

    // One of the on-screen controls by its look. Glass would sample every frame of the game behind it.
    private static UIButton MenuButton(GameOverlayViewModel model)
    {
        const double Width = OverGamePlaces.ButtonWidth, Height = OverGamePlaces.ButtonHeight;
        var button = UIButton.FromType(
            UIButtonType.Custom, UIAction.Create(string.Empty, null, null, _ => model.OpenMenuCommand.Run()));
        button.SetImage(ControlPictures.MenuButton(Width, Height, isLit: false), UIControlState.Normal);
        button.SetImage(ControlPictures.MenuButton(Width, Height, isLit: true), UIControlState.Highlighted);
        button.AccessibilityLabel = OverlayTexts.Menu;
        button.TranslatesAutoresizingMaskIntoConstraints = false;
        return button;
    }

    private static UIView Dark(int radius)
    {
        var view = new UIView
        {
            BackgroundColor = s_fill,
            Hidden = true,
            UserInteractionEnabled = false,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        view.Layer.CornerRadius = radius;
        return view;
    }

    private static void Put(UIStackView texts, UIView ground, int beside, int above)
    {
        texts.Axis = UILayoutConstraintAxis.Vertical;
        texts.TranslatesAutoresizingMaskIntoConstraints = false;
        ground.AddSubview(texts);
        NSLayoutConstraint.ActivateConstraints(
        [
            texts.TopAnchor.ConstraintEqualTo(ground.TopAnchor, above),
            texts.BottomAnchor.ConstraintEqualTo(ground.BottomAnchor, -above),
            texts.LeadingAnchor.ConstraintEqualTo(ground.LeadingAnchor, beside),
            texts.TrailingAnchor.ConstraintEqualTo(ground.TrailingAnchor, -beside),
        ]);
    }

    // Digits of one width, so that the line does not tremble as they change.
    private static UILabel Numbers()
    {
        var font = UIFont.MonospacedDigitSystemFontOfSize(13, UIFontWeight.Regular)!;
        var label = Styles.Label(
            UIFontMetrics.GetMetrics(UIFontTextStyle.Footnote.GetConstant()!).GetScaledFont(font), UIColor.White);
        label.Lines = 0;
        return label;
    }

    private static UIColor Of(ImmutableSolidColorBrush brush)
    {
        var color = brush.Color;
        return UIColor.FromRGBA(color.R, color.G, color.B, color.A);
    }
}
