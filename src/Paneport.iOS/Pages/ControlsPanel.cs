// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The panel that adjusts the on-screen controls, on a sheet of glass that leaves them in sight (native-pages.md
// section 26). Its pages hold what belongs to all of them, what belongs to the chosen one, the feel of a stick, and
// what can be added.
internal sealed class ControlsPanel : OverGameSheet
{
    private const int Edge = 16;
    private const int AboveAndBelow = 8;
    private const int LeastHeight = 44;
    private const int Narrow = 344;

    // Beside others a button keeps to its words, more than a stack view asks for (GameMenuRow). Alone in a column it is
    // as wide as the sheet, whose own width counts more than this (Yielding): else its words would hold the whole sheet
    // to them.
    private const float LessThanTheSheet = 998;

    private readonly ControlsEditorViewModel _model;
    private readonly ModelFollower _follower;
    private readonly ModelFollower _macroFollower;
    private readonly NameAlert _word;
    private readonly UIScrollView _scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly NSLayoutConstraint _width;
    private readonly (ShelfMenuItem Item, UIButton Button)[] _buttons;
    private readonly UIView _steps;
    private readonly UIView _way;
    private readonly UILabel _pageTitle = Styles.Text(UIFontTextStyle.Headline, UIColor.White);
    private readonly ControlTitleView _title;
    private readonly ControlsPageView[] _pages;
    private readonly UIStackView _all;
    private ControlsPageView? _shown;

    public ControlsPanel(ControlsEditorViewModel model, UIViewController screen)
        : base(growsFrom: 0)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _macroFollower = new ModelFollower(Draw);
        _word = new NameAlert(screen, () => model.WordQuestion) { Look = UIUserInterfaceStyle.Dark };

        // Larger texts would cover what they are about.
        MaximumContentSizeCategory = UIContentSizeCategory.ExtraExtraExtraLarge;
        _buttons =
        [
            (model.Undo, Sign(model.Undo, "arrow.uturn.backward")),
            (model.Redo, Sign(model.Redo, "arrow.uturn.forward")),
            (model.Try, Words(model.Try, GameMenuRow.PaleButton())),
            (model.Back, Sign(model.Back, "chevron.backward")),
        ];
        _steps = Line(
            _buttons[0].Button, _buttons[1].Button, Gap(), _buttons[2].Button, Words(model.Done, WhiteButton()));
        _pageTitle.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        _way = Line(_buttons[3].Button, _pageTitle, Words(model.Done, WhiteButton()));
        _title = new ControlTitleView(model);
        _pages =
        [
            new AllControlsPage(model), new OneControlPage(model), new StickPage(model), new AddControlsPage(model),
            new PicturePage(model), new MousePage(model), new ChoicePage(model), new MacroPage(model),
            new MacroKeysPage(model), new MenuButtonPage(model),
        ];
        _all = new UIStackView([_steps, _way, _title])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };

        // As the menu, it scrolls where larger texts leave it too little height. A point of the chart has to follow the
        // finger at once.
        _scroll.DelaysContentTouches = false;
        _scroll.Layer.CornerRadius = Radius;
        _scroll.ClipsToBounds = true;
        _scroll.AddSubview(_all);
        Content.AddSubview(_scroll);
        var (content, frame) = (_scroll.ContentLayoutGuide, _scroll.FrameLayoutGuide);
        var height = frame.HeightAnchor.ConstraintEqualTo(content.HeightAnchor);
        height.Priority = (float)UILayoutPriority.DefaultLow;
        _width = WidthAnchor.ConstraintEqualTo(Narrow).Yielding();
        NSLayoutConstraint.ActivateConstraints(
        [
            .. Fill(_scroll, Content),
            height,
            _width,
            content.WidthAnchor.ConstraintEqualTo(frame.WidthAnchor),
            _all.TopAnchor.ConstraintEqualTo(content.TopAnchor, AboveAndBelow),
            _all.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor, Edge),
            _all.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor, -Edge),
            _all.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -AboveAndBelow),
        ]);
        model.Controls.Changed += OnChanged;
        _follower.Start(model);
        _macroFollower.Start(model.Macro);
    }

    // How wide it is now, for whoever finds it a place beside the chosen control.
    public double Width => (double)_width.Constant;

    // The other pages need nothing on the screen.
    public bool LeavesTheChosenInSight => HasSteps || _model.Page == ControlsPage.Picture;

    // The pages without a way back have the steps in its place.
    private bool HasSteps => _model.Page is ControlsPage.All or ControlsPage.One or ControlsPage.MenuButton;

    // The page that shows, for the walk, which cannot tap.
    public ControlsPageView Shown => _pages[(int)PageOf(_model)];

    // The game is over, and its model with it.
    public void Leave()
    {
        _model.Controls.Changed -= OnChanged;
        _follower.Stop();
        _macroFollower.Stop();
        foreach (var page in _pages)
        {
            page.Leave();
        }

        _word.Show();
    }

    // What a tap on a button of the alert does, for the walk, which cannot tap one.
    public void AnswerWord(string word) => _word.Answer(word);

    // The sliders move with the finger, so this does not wait for the follower.
    private void OnChanged(object? sender, EventArgs e) => Draw();

    private void Draw()
    {
        var page = Shown;
        if (!ReferenceEquals(page, _shown))
        {
            // Only one page is there at a time: a hidden one would still ask for its width, which made the panel wider
            // than it is meant to be and let it cover the chosen control.
            _shown?.RemoveFromSuperview();
            _shown = page;
            _all.AddArrangedSubview(page);
            _steps.Hidden = !HasSteps;
            _way.Hidden = !_steps.Hidden;
            _title.Hidden = _steps.Hidden;
            _scroll.ContentOffset = CoreGraphics.CGPoint.Empty;
        }

        _width.Constant = (nfloat)page.Width;
        _pageTitle.Text = _model.Title;
        _title.Draw();
        page.Draw();
        foreach (var (item, button) in _buttons)
        {
            button.Enabled = item.Command.CanExecute(null);
        }

        _word.Show();
    }

    // Keys are added from the same keyboard on which the player chooses what a control sends.
    private static ControlsPage PageOf(ControlsEditorViewModel model) =>
        model.Page == ControlsPage.Add && model.Controls.Preset.Kind == ControlPresetKind.KeyboardMouse
            ? ControlsPage.Sends
            : model.Page;

    private static UIStackView Line(params UIView[] views) => new(views)
    {
        Alignment = UIStackViewAlignment.Center,
        Spacing = 8,
    };

    private static UIView Gap()
    {
        var gap = new UIView();
        gap.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        return gap;
    }

    // One of Apple's signs without a ground, whose words only VoiceOver says.
    public static UIButton Sign(ShelfMenuItem item, string sign)
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.BaseForegroundColor = UIColor.White;
        configuration.Image = UIImage.GetSystemImage(sign);
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => item.Command.Run()));
        button.AccessibilityLabel = item.Text;
        button.WidthAnchor.ConstraintEqualTo(LeastHeight).Active = true;
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(LeastHeight).Active = true;
        return button;
    }

    public static UIButton Words(ShelfMenuItem item, UIButtonConfiguration configuration)
    {
        configuration.Title = item.Text;
        var button = UIButton.GetButton(configuration, MenuActions.For(item));
        button.SetContentHuggingPriority(LessThanTheSheet, UILayoutConstraintAxis.Horizontal);
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(LeastHeight).Active = true;
        return button;
    }

    // Black on white, as the way back to the game in the menu.
    public static UIButtonConfiguration WhiteButton()
    {
        var configuration = GameMenuRow.PaleButton();
        configuration.BaseBackgroundColor = UIColor.White;
        configuration.BaseForegroundColor = UIColor.Black;
        return configuration;
    }
}
