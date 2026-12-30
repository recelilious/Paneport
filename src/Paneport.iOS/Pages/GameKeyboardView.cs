// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Input;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The app's own keyboard over a running game (input.md section 7.1): a bar with iOS's own buttons and slider, and the
// keys below it. The ground and the keys let the game show through as much as the player wants, and the bar stays as it
// is, so that the way back can always be seen.
//
// As with everything over a running game, no code of ours runs while UIKit lays it out (OverGameView).
internal sealed class GameKeyboardView : UIView
{
    private const int LeastWidthOfTheSlider = 80;
    private const int WidthOfTheSlider = 150;

    private readonly KeyboardViewModel _model;
    private readonly ModelFollower _follower;
    private readonly UIView _ground = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly BoardView _board;
    private readonly UISlider _opacity = new();
    private readonly UIButton _turn;
    private readonly UIButton _move;
    private readonly NSLayoutConstraint _left;
    private readonly NSLayoutConstraint _top;
    private readonly NSLayoutConstraint _width;
    private readonly NSLayoutConstraint _height;
    private readonly NSLayoutConstraint _leftOfTheBoard;
    private readonly NSLayoutConstraint _topOfTheBoard;
    private CGSize _screen;
    private Thickness _safeArea;

    public GameKeyboardView(KeyboardViewModel model, UIView over, TouchReporter reporter)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        Hidden = true;
        TranslatesAutoresizingMaskIntoConstraints = false;
        MaximumContentSizeCategory = UIContentSizeCategory.Large;
        // What iOS's paste button gives to this view.
        PasteConfiguration = new UIPasteConfiguration(typeof(NSString));

        var keys = model.Keys;
        _board = new BoardView(
            keys.Began,
            (finger, isCancelled) =>
            {
                if (isCancelled)
                {
                    keys.Cancelled(finger);
                }
                else
                {
                    keys.Ended(finger);
                }
            },
            keys.StateOf,
            // iOS makes a touch of a click too, which reaches the game as that of the mouse (input.md section 7).
            touch => reporter.DropsIndirectPointer && touch.Type == UITouchType.IndirectPointer,
            KeyboardTexts.Locked);
        _ground.BackgroundColor = UIColor.Black.ColorWithAlpha(0.42f);
        _ground.Layer.CornerRadius = 18;
        _ground.UserInteractionEnabled = false;

        var opacity = model.Opacity;
        _opacity.MinValue = opacity.Minimum;
        _opacity.MaxValue = opacity.Maximum;
        _opacity.MinimumTrackTintColor = UIColor.White;
        _opacity.AccessibilityLabel = opacity.Name;
        _opacity.ValueChanged += (sender, _) => opacity.Change((int)Math.Round(((UISlider)sender!).Value));
        _turn = Words(() => model.Turn);
        _move = Words(() => model.Move);
        var close = Words(() => model.Close);
        Name(close, model.Close);
        var bar = new UIStackView([close, Gap(), _opacity, PasteButton(), _move, _turn])
        {
            Alignment = UIStackViewAlignment.Center,
            Spacing = 8,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        AddSubviews(_ground, bar, _board);
        over.AddSubview(this);

        var widthOfTheSlider = _opacity.WidthAnchor.ConstraintEqualTo(WidthOfTheSlider);
        widthOfTheSlider.Priority = (float)UILayoutPriority.DefaultLow;
        _left = LeadingAnchor.ConstraintEqualTo(over.LeadingAnchor);
        _top = TopAnchor.ConstraintEqualTo(over.TopAnchor);
        _width = WidthAnchor.ConstraintEqualTo(0);
        _height = HeightAnchor.ConstraintEqualTo(0);
        _leftOfTheBoard = _board.LeadingAnchor.ConstraintEqualTo(LeadingAnchor);
        _topOfTheBoard = _board.TopAnchor.ConstraintEqualTo(TopAnchor);
        const float Beside = 8;
        NSLayoutConstraint.ActivateConstraints(
        [
            _left,
            _top,
            _width,
            _height,
            _leftOfTheBoard,
            _topOfTheBoard,
            _ground.TopAnchor.ConstraintEqualTo(TopAnchor),
            _ground.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            _ground.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _ground.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            bar.TopAnchor.ConstraintEqualTo(TopAnchor),
            bar.HeightAnchor.ConstraintEqualTo((float)OverGamePlaces.HeightOfTheKeyboardBar),
            bar.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, Beside).Yielding(),
            bar.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -Beside).Yielding(),
            _opacity.WidthAnchor.ConstraintGreaterThanOrEqualTo(LeastWidthOfTheSlider).Yielding(),
            widthOfTheSlider,
        ]);

        keys.KeysChanged += OnKeysChanged;
        _follower.Start(model);
    }

    // What the walk looks at, because it cannot touch.
    public BoardView Board => _board;

    public UISlider Opacity => _opacity;

    // Where it stands, in points from the upper left corner of the screen.
    public KeyboardPlace Place => OverGamePlaces.Keyboard(
        (double)_screen.Width,
        (double)_screen.Height,
        _safeArea.Left,
        _safeArea.Top,
        _safeArea.Right,
        _safeArea.Bottom,
        _model.Page,
        _model.IsAtTheTop);

    public void Fit(CGSize screen, Thickness safeArea)
    {
        if (screen != _screen || safeArea != _safeArea)
        {
            (_screen, _safeArea) = (screen, safeArea);
            Draw();
        }
    }

    // The game is over, and its model with it.
    public void Leave()
    {
        _model.Keys.KeysChanged -= OnKeysChanged;
        _follower.Stop();
    }

    // A finger between the buttons does nothing. Without this UIKit would send it on to the game.
    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
    }

    public override void Paste(NSItemProvider[] itemProviders)
    {
        if (itemProviders.FirstOrDefault(one => one.CanLoadObject(typeof(NSString))) is { } provider)
        {
            var model = _model;
            provider.LoadObject<NSString>((text, _) =>
            {
                var pasted = text?.ToString();
                DispatchQueue.MainQueue.DispatchAsync(() => model.Paste(pasted));
            });
        }
        else
        {
            _model.Paste(null);
        }
    }

    // A key lights with the finger, so this does not wait for the follower.
    private void OnKeysChanged(object? sender, EventArgs e) => _board.Light();

    private void Draw()
    {
        Hidden = !_model.IsShown;
        if (Hidden || _screen.Width <= 0)
        {
            return;
        }

        var place = Place;
        (_left.Constant, _top.Constant) = ((nfloat)place.Whole.Left, (nfloat)place.Whole.Top);
        (_width.Constant, _height.Constant) = ((nfloat)place.Whole.Width, (nfloat)place.Whole.Height);
        _leftOfTheBoard.Constant = (nfloat)(place.Board.Left - place.Whole.Left);
        _topOfTheBoard.Constant = (nfloat)(place.Board.Top - place.Whole.Top);
        _board.Show(_model.Layout, place.UnitWidth, place.UnitHeight);
        _ground.Alpha = _board.Alpha = (nfloat)(_model.Opacity.Number / 100.0);
        Name(_turn, _model.Turn);
        Name(_move, _model.Move);
        _opacity.AccessibilityValue = _model.Opacity.Value;
        if (!_opacity.Tracking)
        {
            _opacity.SetValue(_model.Opacity.Number, false);
        }
    }

    // The item is asked for at the tap, because its words change with what it does.
    private static UIButton Words(Func<ShelfMenuItem> item)
    {
        var configuration = GameMenuRow.PaleButton();
        configuration.ButtonSize = UIButtonConfigurationSize.Small;
        // Lower than a finger wants it, which the button itself is not, and as high as the paste button.
        var ground = configuration.Background;
        ground.BackgroundInsets = new NSDirectionalEdgeInsets(5, 0, 5, 0);
        configuration.Background = ground;
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => item().Command.Run()));
        button.HeightAnchor.ConstraintEqualTo((float)OverGamePlaces.HeightOfTheKeyboardBar).Active = true;
        button.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        button.SetContentCompressionResistancePriority(999, UILayoutConstraintAxis.Horizontal);
        return button;
    }

    private static void Name(UIButton button, ShelfMenuItem item)
    {
        var configuration = button.Configuration!;
        if (configuration.Title != item.Text)
        {
            configuration.Title = item.Text;
            button.Configuration = configuration;
        }
    }

    // iOS shows this button itself, so that it asks nothing before the app gets what was copied. It works only while it
    // can be read, so its ground does not let the game through. Its height is its own: iOS leaves the word out of one
    // that is lower, and draws only its ground.
    private UIPasteControl PasteButton() =>
        new(new UIPasteControlConfiguration
        {
            DisplayMode = UIPasteControlDisplayMode.LabelOnly,
            CornerStyle = UIButtonConfigurationCornerStyle.Capsule,
            BaseBackgroundColor = UIColor.FromWhiteAlpha(0.28f, 1),
            BaseForegroundColor = UIColor.White,
        })
        {
            Target = this,
        };

    private static UIView Gap()
    {
        var gap = new UIView();
        gap.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        return gap;
    }
}
