// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The menu in a game: the way back and the end, and below them the rows, on a sheet of Apple's glass (native-pages.md
// section 26).
internal sealed class GameMenuPanel : UIView
{
    private const int Radius = 34;
    private const int Edge = 16;
    private const int LeastWidthOfTheEnd = 112;
    private const double SecondsToOpen = 0.3;

    // How small it is as it begins to open.
    private const double Smaller = 0.9;

    private readonly GameMenuViewModel _model;
    private readonly ModelFollower _follower;
    private readonly QuestionAlert _question;
    private readonly UIGlassEffect _effect = UIGlassEffect.Create(UIGlassEffectStyle.Regular);
    private readonly UIVisualEffectView _glass;
    private readonly UIScrollView _scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UIStackView _buttons;
    private readonly UIStackView _all;
    private readonly UILabel _note = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private IReadOnlyList<RowViewModel> _shown = [];
    private GameMenuRow[] _rows = [];
    private bool _isOpen;

    public GameMenuPanel(GameMenuViewModel model, UIViewController screen)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _question = new QuestionAlert(screen, model) { Look = UIUserInterfaceStyle.Dark };
        Hidden = true;
        TranslatesAutoresizingMaskIntoConstraints = false;

        // Glass must not be made transparent, so it comes and goes as an effect, and what stands on it fades.
        _glass = new UIVisualEffectView((UIVisualEffect?)null)
        {
            CornerConfiguration = UICornerConfiguration.CreateUniformCorners(UICornerRadius.CreateFixed(Radius)),
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _glass.ContentView.Alpha = 0;
        _buttons = new UIStackView([ResumeButton(model.Resume), EndButton(model.End)]) { Spacing = 8 };
        _all = new UIStackView([_buttons])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _all.SetCustomSpacing(Edge / 2, _buttons);
        _all.AddArrangedSubview(_note);

        // The rows scroll where the phone's keyboard or the largest texts leave them no room.
        _scroll.Layer.CornerRadius = Radius;
        _scroll.ClipsToBounds = true;
        _scroll.AddSubview(_all);
        _glass.ContentView.AddSubview(_scroll);
        AddSubview(_glass);
        var (content, frame) = (_scroll.ContentLayoutGuide, _scroll.FrameLayoutGuide);
        var height = frame.HeightAnchor.ConstraintEqualTo(content.HeightAnchor);
        height.Priority = (float)UILayoutPriority.DefaultHigh;
        NSLayoutConstraint.ActivateConstraints(
        [
            .. Fill(_glass, this),
            .. Fill(_scroll, _glass.ContentView),
            height,
            content.WidthAnchor.ConstraintEqualTo(frame.WidthAnchor),
            _all.TopAnchor.ConstraintEqualTo(content.TopAnchor, Edge),
            _all.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor, Edge),
            _all.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor, -Edge),
            _all.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -Edge / 2),
        ]);
        _follower.Start(model);
    }

    // It grows out of its button, which stands at its top right corner.
    public void Open()
    {
        _isOpen = true;
        AccessibilityViewIsModal = true;
        _scroll.ContentOffset = CGPoint.Empty;
        Arrange();
        if (Hidden)
        {
            Hidden = false;
            Superview?.LayoutIfNeeded();
            Transform = Small();
        }

        Change(() =>
        {
            _glass.Effect = _effect;
            _glass.ContentView.Alpha = 1;
            Transform = CGAffineTransform.MakeIdentity();
        });
        _scroll.FlashScrollIndicators();
    }

    public void Close()
    {
        _isOpen = false;
        AccessibilityViewIsModal = false;
        Change(() =>
        {
            _glass.Effect = null;
            _glass.ContentView.Alpha = 0;
            Transform = Small();
        });
    }

    // The game is over, and its model has let go of the question.
    public void Leave()
    {
        _follower.Stop();
        foreach (var row in _rows)
        {
            row.Leave();
        }

        _question.Show();
    }

    // What a tap on a button of the alert does, for the walk, which cannot tap one.
    public void Answer(bool yes) => _question.Answer(yes);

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
            (nfloat)Smaller, 0, 0, (nfloat)Smaller, (nfloat)(width * lost), (nfloat)(-height * lost));
    }

    private void Arrange()
    {
        var largest = Styles.HasLargestTexts;
        _buttons.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        foreach (var row in _rows)
        {
            row.Arrange();
        }
    }

    private void Draw()
    {
        if (!ReferenceEquals(_shown, _model.Rows))
        {
            foreach (var row in _rows)
            {
                row.Leave();
                row.RemoveFromSuperview();
            }

            _shown = _model.Rows;
            _rows = [.. _shown.Select(row => new GameMenuRow(row))];
            for (var index = 0; index < _rows.Length; index++)
            {
                _all.InsertArrangedSubview(_rows[index], (nuint)(index + 1));
            }
        }

        _note.Text = _model.Note;
        _note.Hidden = _model.Note.Length == 0;
        _question.Show();
    }

    // Black on white, which glass leaves as they are (Styles.OnTheColorOfTexts).
    private static UIButton ResumeButton(ShelfMenuItem item)
    {
        var configuration = Capsule(UIButtonConfiguration.FilledButtonConfiguration, item);
        configuration.Image = UIImage.GetSystemImage("play.fill");
        configuration.ImagePadding = 8;
        configuration.BaseBackgroundColor = UIColor.White;
        configuration.BaseForegroundColor = UIColor.Black;
        return UIButton.GetButton(configuration, MenuActions.For(item));
    }

    private static UIButton EndButton(ShelfMenuItem item)
    {
        var configuration = Capsule(UIButtonConfiguration.GrayButtonConfiguration, item);
        configuration.BaseForegroundColor = UIColor.SystemRed;
        var button = UIButton.GetButton(configuration, MenuActions.For(item));
        button.SetContentHuggingPriority((float)UILayoutPriority.DefaultHigh, UILayoutConstraintAxis.Horizontal);
        button.WidthAnchor.ConstraintGreaterThanOrEqualTo(LeastWidthOfTheEnd).Active = true;
        return button;
    }

    private static UIButtonConfiguration Capsule(UIButtonConfiguration configuration, ShelfMenuItem item)
    {
        configuration.Title = item.Text;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        return configuration;
    }

    private static NSLayoutConstraint[] Fill(UIView view, UIView ground) =>
    [
        view.TopAnchor.ConstraintEqualTo(ground.TopAnchor),
        view.BottomAnchor.ConstraintEqualTo(ground.BottomAnchor),
        view.LeadingAnchor.ConstraintEqualTo(ground.LeadingAnchor),
        view.TrailingAnchor.ConstraintEqualTo(ground.TrailingAnchor),
    ];
}
