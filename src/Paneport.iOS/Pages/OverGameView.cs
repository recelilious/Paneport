// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Media.Immutable;
using CoreGraphics;
using Foundation;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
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
    private const int BesideTheMenu = 12;
    private const double SecondsToMoveThePanel = 0.25;

    // What the panel leaves free around the chosen control, for the frame and its dot.
    private const double AroundTheChosen = 16;

    private static readonly UIColor s_fill = Of(PadPalette.Plain.Fill);

    // Beside the open menu the texts can stand over on-screen controls, which must not shine through them.
    private static readonly UIColor s_fillBesideTheMenu = s_fill.ColorWithAlpha(0.9f);

    private readonly GameOverlayViewModel _model;
    private readonly RootViewController _screen;
    private readonly ModelFollower _follower;
    private readonly ModelFollower _menuFollower;
    private readonly ModelFollower _panelFollower;
    private readonly ModelFollower _editorFollower;
    private readonly ModelFollower _keyboardFollower;
    private readonly GameControlsView _controls;
    private readonly AdjustingView _adjusting;
    private readonly GameKeyboardView? _keyboard;
    private readonly UIButton _button;
    private readonly UIButton _continue;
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
    private readonly NSLayoutConstraint _middleOfThePanel;

    // The button of the menu stands where the player put it and covers no control (MenuButtonPlaces). The texts keep
    // out of its way.
    private readonly NSLayoutConstraint _acrossOfTheButton;
    private readonly NSLayoutConstraint _downOfTheButton;
    private readonly NSLayoutConstraint _widthOfTheButton;
    private readonly NSLayoutConstraint _heightOfTheButton;
    private readonly NSLayoutConstraint _topOfTheTexts;
    private PresetPicture? _picture;
    private int _drawnSize;
    private bool _isOpen;
    private bool _areTextsBesideTheMenu;
    private bool _isAdjusting;

    private bool _isTouched;

    // What the place of the panel was found for.
    private (ControlsPage Page, int Chosen, bool IsPicture, double X, double Y, nfloat Width, UIEdgeInsets SafeArea)
        _placed;

    public OverGameView(GameOverlayViewModel model, RootViewController screen, GameInputRouter router)
    {
        _model = model;
        _screen = screen;
        _follower = new ModelFollower(Draw);
        _menuFollower = new ModelFollower(PlaceTheTexts);
        _panelFollower = new ModelFollower(Draw);
        _editorFollower = new ModelFollower(MoveThePanel);
        _keyboardFollower = new ModelFollower(PlaceTheButton);
        _controls = new GameControlsView(model.Controls, router, screen.TouchReporter)
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _menu = new GameMenuPanel(model.Menu, screen);
        _adjusting = new AdjustingView(model.Controls.Editor.Controls)
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _panel = new ControlsPanel(model.Controls.Editor, screen);
        _button = MenuButton(model);
        _continue = ContinueButton(model.Controls.Continue);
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
        AddSubviews(_controls, _adjusting);
        if (model.Keyboard is { } keyboard)
        {
            _keyboard = new GameKeyboardView(keyboard, this, screen.TouchReporter);
        }

        AddSubviews(_top, _middle, _button, _continue, _beside, _menu, _panel);

        // What the menu leaves free, where the texts stand meanwhile.
        var safe = SafeAreaLayoutGuide;
        var free = new UILayoutGuide();
        AddLayoutGuide(free);
        _allFree = free.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor);
        _freeOfTheMenu = free.TrailingAnchor.ConstraintEqualTo(_menu.LeadingAnchor, -BesideTheMenu);

        // As far to the right as OverGamePlaces allows (RightOfTheMenu).
        var rightOfTheMenu = _menu.TrailingAnchor.ConstraintEqualTo(TrailingAnchor);
        rightOfTheMenu.Priority = (float)UILayoutPriority.DefaultLow;
        const float Edge = (float)OverGamePlaces.Edge;
        _panelAtTheTop = _panel.TopAnchor.ConstraintEqualTo(safe.TopAnchor, Edge);
        _panelBelowTheTexts = _panel.TopAnchor.ConstraintEqualTo(_top.BottomAnchor, Edge);
        _middleOfThePanel = _panel.CenterXAnchor.ConstraintEqualTo(LeadingAnchor);
        _acrossOfTheButton = _button.CenterXAnchor.ConstraintEqualTo(LeadingAnchor);
        _downOfTheButton = _button.CenterYAnchor.ConstraintEqualTo(TopAnchor);
        _widthOfTheButton = _button.WidthAnchor.ConstraintEqualTo((float)ControlPlaces.LeastTouch);
        _heightOfTheButton = _button.HeightAnchor.ConstraintEqualTo((float)ControlPlaces.LeastTouch);
        _topOfTheTexts = _top.TopAnchor.ConstraintEqualTo(safe.TopAnchor, Edge);
        NSLayoutConstraint.ActivateConstraints(
        [
            _acrossOfTheButton,
            _downOfTheButton,
            _widthOfTheButton,
            _heightOfTheButton,

            _continue.TopAnchor.ConstraintEqualTo(_button.TopAnchor),
            _continue.CenterXAnchor.ConstraintEqualTo(_button.CenterXAnchor),
            _continue.WidthAnchor.ConstraintEqualTo(_button.WidthAnchor),
            _continue.HeightAnchor.ConstraintEqualTo(_button.HeightAnchor),

            .. Fill(_controls),
            .. Fill(_adjusting),
            .. Fill(_beside),

            _menu.TopAnchor.ConstraintEqualTo(safe.TopAnchor, Edge),
            _menu.TrailingAnchor.ConstraintLessThanOrEqualTo(safe.TrailingAnchor),
            _menu.TrailingAnchor.ConstraintLessThanOrEqualTo(
                TrailingAnchor, -(float)OverGamePlaces.LeastRightOfTheMenu),
            rightOfTheMenu,
            _menu.LeadingAnchor.ConstraintGreaterThanOrEqualTo(safe.LeadingAnchor, Edge),
            _menu.BottomAnchor.ConstraintLessThanOrEqualTo(safe.BottomAnchor, -Edge),

            _panelAtTheTop,
            _middleOfThePanel,
            _panel.WidthAnchor.ConstraintLessThanOrEqualTo(safe.WidthAnchor, 1, -2 * Edge),
            _panel.BottomAnchor.ConstraintLessThanOrEqualTo(safe.BottomAnchor),

            free.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor),
            _allFree,
            _topOfTheTexts,
            _top.CenterXAnchor.ConstraintEqualTo(free.CenterXAnchor),
            _top.WidthAnchor.ConstraintLessThanOrEqualTo(free.WidthAnchor),
            _top.WidthAnchor.ConstraintLessThanOrEqualTo(safe.WidthAnchor, (float)OverGamePlaces.ShareOfTheTexts, 0),

            _middle.CenterXAnchor.ConstraintEqualTo(CenterXAnchor),
            _middle.CenterYAnchor.ConstraintEqualTo(CenterYAnchor),
            _middle.WidthAnchor.ConstraintLessThanOrEqualTo(
                safe.WidthAnchor, (float)OverGamePlaces.ShareOfTheTexts, 0),
        ]);
        _follower.Start(model);
        _menuFollower.Start(model.Menu);
        _panelFollower.Start(model.Controls);
        _editorFollower.Start(model.Controls.Editor);
        if (model.Keyboard is not null)
        {
            _keyboardFollower.Start(model.Keyboard);
        }

        model.Controls.Editor.Controls.Changed += OnEdited;
    }

    // What the walk looks at and works, because it cannot tap.
    public GameOverlayViewModel Model => _model;

    public GameControlsView Controls => _controls;

    public AdjustingView Adjusting => _adjusting;

    public ControlsPanel Panel => _panel;

    public GameKeyboardView? Keyboard => _keyboard;

    public UIButton Continue => _continue;

    public UIButton Button => _button;

    public UIControl Beside => _beside;

    public UIView Texts => _top;

    public GameMenuPanel Menu => _menu;

    // How large the screen is, and what of it iOS keeps free.
    public void Fit(CGSize screen, Thickness safeArea)
    {
        _controls.Fit(screen, safeArea);
        _keyboard?.Fit(screen, safeArea);
        PlaceTheButton();
    }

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
            var menu = _model.Menu;
            (menu.Page == GameMenuPage.Main ? menu.Resume : menu.Back).Command.Run();
            return true;
        }

        if (_model.Controls.IsAdjusting)
        {
            _model.Controls.Editor.Done.Command.Run();
            return true;
        }

        if (_model.Keyboard is { IsShown: true } keyboard)
        {
            keyboard.Close.Command.Run();
            return true;
        }

        return false;
    }

    // The game is over, and its model with it.
    public void Leave()
    {
        _follower.Stop();
        _menuFollower.Stop();
        _panelFollower.Stop();
        _editorFollower.Stop();
        _keyboardFollower.Stop();
        _model.Controls.Editor.Controls.Changed -= OnEdited;
        _controls.Leave();
        _adjusting.Leave();
        _keyboard?.Leave();
        _panel.Leave();
        _menu.Leave();
    }

    private void Draw()
    {
        PlaceThePicture();
        PlaceTheButton();
        var controls = _model.Controls;

        // While the controls are adjusted it is one of them: the fingers move it (AdjustingView) and open nothing.
        _button.Hidden = !_model.IsRunning || _model.IsMenuOpen || controls.IsTrying;
        _button.UserInteractionEnabled = _button.IsAccessibilityElement = !controls.IsAdjusting;
        _continue.Hidden = !_model.IsRunning || !controls.IsTrying;
        Say(_notice, _model.NoticeText);
        Say(_keyboardNotice, _model.KeyboardNoticeText);
        Say(_status, _model.StatusText);
        Show(_numbers, _model.HudText);
        _numbers.TextAlignment = _model.HudText.Contains('\n', StringComparison.Ordinal)
            ? UITextAlignment.Natural
            : UITextAlignment.Center;

        // The panel needs the room of the numbers, but a notice stays.
        _numbers.Hidden |= controls.IsAdjusting;
        PlaceTheTexts();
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

    // The texts stand beside the open menu. Its other pages, which are wider, leave them no room.
    private void PlaceTheTexts()
    {
        var isWide = _model.IsMenuOpen && _model.Menu.Page != GameMenuPage.Main;
        _top.Hidden = isWide || !_model.IsTopPanelShown
            || (_notice.Hidden && _keyboardNotice.Hidden && _numbers.Hidden);
        var areBeside = _model.IsMenuOpen && !isWide;
        if (areBeside != _areTextsBesideTheMenu)
        {
            _areTextsBesideTheMenu = areBeside;
            (areBeside ? _allFree : _freeOfTheMenu).Active = false;
            (areBeside ? _freeOfTheMenu : _allFree).Active = true;
        }
    }

    // It also comes with another screen.
    private void OnEdited(object? sender, EventArgs e)
    {
        PlaceTheButton();
        MoveThePanel();
    }

    // The game's picture makes room for the controls beside it.
    private void PlaceThePicture()
    {
        var picture = _model.Controls.Picture;
        if (picture != _picture)
        {
            _picture = picture;
            _screen.GameView.ShowPicture(picture);
        }
    }

    // The button of the menu goes out of the way of the controls and of the app's keyboard, and the texts go below what
    // stands in theirs.
    private void PlaceTheButton()
    {
        var controls = _model.Controls;
        var (width, safe) = ((double)Bounds.Width, SafeAreaInsets);
        var (left, over, right) = ((double)safe.Left, (double)safe.Top, (double)safe.Right);
        var places = controls.Editor.Controls.Places;
        KeyboardPlace? keyboard =
            _keyboard is not null && _model.Keyboard is { IsShown: true } ? _keyboard.Place : null;
        var place = MenuButtonPlaces.Of(
            places, controls.AreShown, controls.Picture.IsBesideControls, keyboard?.Whole);
        _acrossOfTheButton.Constant = (nfloat)place.Center.X;
        _downOfTheButton.Constant = (nfloat)place.Center.Y;
        _widthOfTheButton.Constant = (nfloat)place.Width;
        _heightOfTheButton.Constant = (nfloat)place.Height;
        DrawTheButton(places.Preset.MenuButton, place);

        // The menu stays at the right, and grows from the corner that is nearer to its button.
        var middleOfTheMenu = width - OverGamePlaces.RightOfTheMenu(right) - (GameMenuPanel.WidthOfTheMenu / 2.0);
        _menu.GrowsFrom = place.Center.X > middleOfTheMenu ? 1 : -1;
        var top = keyboard is { } keys && _model.Keyboard!.IsAtTheTop
            ? OverGamePlaces.TopBelowTheKeyboard(keys) - over
            : OverGamePlaces.Edge;

        // While the controls are adjusted a notice stays at the edge, because the panel below it needs the room.
        _topOfTheTexts.Constant = (nfloat)(controls.IsAdjusting
            ? OverGamePlaces.Edge
            : OverGamePlaces.TopOfTheTexts(
                top, place, width, (double)Bounds.Height, left, over, right, controls.AreShown ? places.All : []));
    }

    private void DrawTheButton(PresetMenuButton button, PadRect place)
    {
        _button.Alpha = button.Strength / 100f;
        if (_drawnSize == button.Size)
        {
            return;
        }

        _drawnSize = button.Size;
        var side = MenuButtonPlaces.Drawn * button.Size / 100;
        _button.SetImage(
            ControlPictures.MenuButton(place.Width, place.Height, side, isLit: false), UIControlState.Normal);
        _button.SetImage(
            ControlPictures.MenuButton(place.Width, place.Height, side, isLit: true), UIControlState.Highlighted);
    }

    // For another control, another page and another screen, and when a finger has let go of a control. It would be
    // in the way of the finger to move before.
    private void MoveThePanel()
    {
        var editor = _model.Controls.Editor;
        var isTouched = editor.Controls.IsTouched;

        // The picture changes its middle with its size, and the panel stays under the finger on its slider then.
        var isPicture = editor.Controls.IsPictureChosen;
        var place = isPicture ? default : editor.Controls.ChosenPlace ?? default;
        var wanted = (editor.Page, editor.Controls.Chosen, isPicture, place.X, place.Y, Bounds.Width, SafeAreaInsets);
        var hasRested = _isTouched && !isTouched;
        _isTouched = isTouched;
        if (_isAdjusting && !isTouched && (hasRested || wanted != _placed))
        {
            _placed = wanted;
            PlaceThePanel();
        }
    }

    private void Turn()
    {
        _beside.Hidden = !_isOpen;
        _top.BackgroundColor = _isOpen ? s_fillBesideTheMenu : s_fill;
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
        _adjusting.Show(_isAdjusting);
        if (_isAdjusting)
        {
            PlaceThePanel();
            _panel.Open();
        }
        else
        {
            _panel.Close();
        }

        UIAccessibility.PostNotification(
            UIAccessibilityPostNotification.ScreenChanged,
            _isAdjusting ? _panel : _model.Controls.IsTrying ? _continue : _button);
    }

    // The panel leaves the chosen control in sight, and stays where it is as long as it does.
    private void PlaceThePanel()
    {
        var editor = _model.Controls.Editor.Controls;
        var (from, to) = ((double)SafeAreaInsets.Left, (double)(Bounds.Width - SafeAreaInsets.Right));
        var middleNow = _panel.Hidden || !_panel.LeavesTheChosenInSight
            ? (from + to) / 2
            : (double)_middleOfThePanel.Constant;

        // How far down the page reaches that shows now.
        LayoutIfNeeded();
        var (left, right) = (middleNow, middleNow);
        if (_panel.LeavesTheChosenInSight
            && editor.ChosenPlace is { } chosen
            && chosen.Y - (chosen.Height / 2) - AroundTheChosen < _panel.Center.Y + (_panel.Bounds.Height / 2))
        {
            var half = (chosen.Width / 2) + AroundTheChosen;
            (left, right) = (chosen.X - half, chosen.X + half);
        }

        var middle = (nfloat)OverGamePlaces.MiddleOfThePanel(from, to, _panel.Width, middleNow, left, right);
        if (middle == _middleOfThePanel.Constant)
        {
            return;
        }

        _middleOfThePanel.Constant = middle;
        if (!_panel.Hidden)
        {
            Animate(SecondsToMoveThePanel, LayoutIfNeeded);
        }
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
        var button = UIButton.FromType(
            UIButtonType.Custom, UIAction.Create(string.Empty, null, null, _ => model.OpenMenuCommand.Run()));
        button.AccessibilityLabel = OverlayTexts.Menu;
        button.TranslatesAutoresizingMaskIntoConstraints = false;
        return button;
    }

    // It takes exactly the place of the menu's button, while the player tries what was adjusted.
    private static UIButton ContinueButton(ShelfMenuItem item)
    {
        var configuration = GameMenuRow.PaleButton();
        configuration.Image = UIImage.GetSystemImage("slider.horizontal.3");
        configuration.ContentInsets = NSDirectionalEdgeInsets.Zero;
        configuration.BaseBackgroundColor = s_fill.ColorWithAlpha(0.9f);
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => item.Command.Run()));
        button.AccessibilityLabel = item.Text;
        button.Hidden = true;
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
