// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The menu in a game: the way back and the end, below them what opens the panel of the on-screen controls and the
// app's keyboard, and then the rows, on a sheet of Apple's glass (native-pages.md section 26). The presets with their
// pictures are a second page of the same sheet, which is wider, and what the player pastes there is a third.
internal sealed class GameMenuPanel : OverGameSheet
{
    private const int Edge = 16;
    public const int WidthOfTheMenu = 384;
    private const int WidthOfThePresets = 680;
    private const double SecondsToTurn = 0.2;
    private const int WidthOfTheEnd = 112;
    private const int LeastHeightOfATool = 44;

    // How much darker than the glass the ground of the red title is, which needs it more.
    private const float DarknessOfTheEnd = 0.45f;

    private readonly GameMenuViewModel _model;
    private readonly ModelFollower _follower;

    // The text of the keyboard's button is its row's, of whose change the menu's model says nothing.
    private readonly ModelFollower _keysFollower;
    private readonly QuestionAlert _question;
    private readonly UIScrollView _scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UIStackView _buttons;
    private readonly UIStackView _tools;
    private readonly UIButton _adjust;
    private readonly UIButton? _keys;
    private readonly NSLayoutConstraint _widthOfTheEnd;
    private readonly UIStackView _all;
    private readonly PresetsMenuPage _presets;
    private readonly UIStackView _pages = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly NSLayoutConstraint _width;
    private readonly NSLayoutConstraint _aboveThePage;
    private readonly UILabel _note = GameMenuRow.SmallText();
    private UIView? _page;
    private PastedPresetPage? _pasted;
    private UIView? _added;
    private IReadOnlyList<RowViewModel> _shown = [];
    private GameMenuRow[] _rows = [];

    // It hangs from its button, which stands at its upper right corner.
    public GameMenuPanel(GameMenuViewModel model, UIViewController screen)
        : base(growsFrom: 1)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _keysFollower = new ModelFollower(Draw);
        _question = new QuestionAlert(screen, model) { Look = UIUserInterfaceStyle.Dark };
        var end = EndButton(model.End);
        _widthOfTheEnd = end.WidthAnchor.ConstraintEqualTo(WidthOfTheEnd).Yielding();
        _buttons = new UIStackView([ResumeButton(model.Resume), end]) { Spacing = 8 };
        _adjust = ToolFor(model.Adjust, "slider.horizontal.3");
        _keys = model.Keys is { } keys ? ToolFor(keys, "keyboard") : null;
        _tools = new UIStackView(_keys is null ? [_adjust] : [_adjust, _keys])
        {
            Distribution = UIStackViewDistribution.FillEqually,
            Spacing = 8,
        };
        _all = new UIStackView([_buttons, _tools]) { Axis = UILayoutConstraintAxis.Vertical };
        _all.SetCustomSpacing(Edge / 2, _buttons);
        _all.SetCustomSpacing(Edge / 2, _tools);
        _all.AddArrangedSubview(_note);
        _presets = new PresetsMenuPage(model);

        // The rows scroll where the largest texts leave them no room, so the sheet's wish to be as high as they are is
        // weaker than what keeps them from being squeezed.
        _scroll.Layer.CornerRadius = Radius;
        _scroll.ClipsToBounds = true;
        _scroll.AddSubview(_pages);
        Content.AddSubview(_scroll);
        var (content, frame) = (_scroll.ContentLayoutGuide, _scroll.FrameLayoutGuide);
        var height = frame.HeightAnchor.ConstraintEqualTo(content.HeightAnchor);
        height.Priority = (float)UILayoutPriority.DefaultLow;
        _width = WidthAnchor.ConstraintEqualTo(WidthOfTheMenu).Yielding();
        _aboveThePage = _pages.TopAnchor.ConstraintEqualTo(content.TopAnchor, Edge);
        NSLayoutConstraint.ActivateConstraints(
        [
            .. Fill(_scroll, Content),
            height,
            _width,
            content.WidthAnchor.ConstraintEqualTo(frame.WidthAnchor),
            _aboveThePage,
            _pages.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor, Edge),
            _pages.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor, -Edge),
            _pages.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -Edge / 2),
        ]);
        _follower.Start(model);
        if (model.Keys is { } typing)
        {
            _keysFollower.Start(typing);
        }
    }

    // What the walk looks at and works, because it cannot tap.
    public PresetsMenuPage Presets => _presets;

    public PastedPresetPage? Pasted => _pasted;

    public override void Open()
    {
        ShowThePage(isOpening: true);
        _scroll.ContentOffset = CGPoint.Empty;
        Arrange();
        base.Open();
        _scroll.FlashScrollIndicators();
    }

    // The game is over, and its model has let go of the question.
    public void Leave()
    {
        _follower.Stop();
        _keysFollower.Stop();
        foreach (var row in _rows)
        {
            row.Leave();
        }

        _presets.Leave();
        _pasted?.Leave();
        _question.Show();
    }

    // What a tap on a button of the alert does, for the walk, which cannot tap one.
    public void Answer(bool yes) => _question.Answer(yes);

    private void Arrange()
    {
        var largest = Styles.HasLargestTexts;
        _buttons.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _tools.Axis = _buttons.Axis;
        _widthOfTheEnd.Active = !largest;

        // A row is higher than its texts, but not with the largest: the next name would stand by the wrong control.
        _all.Spacing = largest ? Edge : 0;
        foreach (var row in _rows)
        {
            row.Arrange();
        }

        _presets.Arrange();
        _pasted?.Arrange();
    }

    // Only one page is there at a time, because a hidden one would still ask for its width. The sheet has its new size
    // at once, and what stands on it fades in. While the sheet goes, it stays as it is.
    private void ShowThePage(bool isOpening = false)
    {
        if (!isOpening && !IsOpen && !Hidden)
        {
            return;
        }

        var page = PageOf(_model);
        if (ReferenceEquals(page, _presets))
        {
            _presets.Draw();
        }

        if (ReferenceEquals(page, _page))
        {
            ShowTheAdded();
            return;
        }

        _page?.RemoveFromSuperview();
        _page = page;
        _pages.AddArrangedSubview(page);
        var isTheMenu = ReferenceEquals(page, _all);
        _width.Constant = isTheMenu ? WidthOfTheMenu : WidthOfThePresets;
        _aboveThePage.Constant = isTheMenu ? Edge : Edge / 2;
        _scroll.ContentOffset = CGPoint.Empty;
        if (Hidden)
        {
            return;
        }

        page.Alpha = 0;
        Superview?.LayoutIfNeeded();
        Animate(SecondsToTurn, () => page.Alpha = 1);
        _scroll.FlashScrollIndicators();
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, page);
    }

    private UIView PageOf(GameMenuViewModel model)
    {
        if (model.Pasted is not { } pasted)
        {
            _pasted?.Leave();
            _pasted = null;
            return model.Page == GameMenuPage.Presets ? _presets : _all;
        }

        if (_pasted is not { } shown || !ReferenceEquals(shown.Pasted, pasted))
        {
            _pasted?.Leave();
            _pasted = shown = new PastedPresetPage(model, pasted);
        }

        return shown;
    }

    // The player sees what was pasted, also where its line is below the edge of the sheet.
    private void ShowTheAdded()
    {
        var added = _presets.Added;
        if (added is not null && !ReferenceEquals(added, _added))
        {
            Superview?.LayoutIfNeeded();
            _scroll.ScrollRectToVisible(added.ConvertRectToView(added.Bounds, _scroll), true);
        }

        _added = added;
    }

    private void Draw()
    {
        // A row that stays keeps its view, so that the switch that a finger has just moved is not made anew under it.
        // The rows never change their order, so those that stay stand in the right one.
        if (!ReferenceEquals(_shown, _model.Rows))
        {
            var before = _shown.Zip(_rows).ToDictionary(pair => pair.First, pair => pair.Second);
            _shown = _model.Rows;
            _rows = [.. _shown.Select(row => before.Remove(row, out var view) ? view : new GameMenuRow(row))];
            foreach (var gone in before.Values)
            {
                gone.Leave();
                gone.RemoveFromSuperview();
            }

            for (var index = 0; index < _rows.Length; index++)
            {
                if (!_all.ArrangedSubviews.Contains(_rows[index]))
                {
                    _all.InsertArrangedSubview(_rows[index], (nuint)(index + 2));
                }
            }
        }

        _adjust.Hidden = !_model.CanAdjust;
        _tools.Hidden = _adjust.Hidden && _keys is null;
        if (_keys is not null && _model.Keys is { } keys)
        {
            var configuration = _keys.Configuration!;
            configuration.Title = keys.ButtonText;
            _keys.Configuration = configuration;
        }

        _note.Text = _model.Note;
        _note.Hidden = _model.Note.Length == 0;
        ShowThePage();
        _question.Show();
    }

    private static UIButton ToolFor(ButtonRowViewModel row, string sign)
    {
        var configuration = GameMenuRow.PaleButton();
        configuration.Title = row.ButtonText;
        configuration.Image = UIImage.GetSystemImage(sign);
        configuration.ImagePadding = 8;
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => row.Command.Run()));
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(LeastHeightOfATool).Active = true;
        return button;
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

    // A light red on dark, because iOS's red cannot be read well on the ground of the other buttons.
    private static UIButton EndButton(ShelfMenuItem item)
    {
        var configuration = Capsule(UIButtonConfiguration.GrayButtonConfiguration, item);
        configuration.BaseBackgroundColor = UIColor.Black.ColorWithAlpha(DarknessOfTheEnd);
        configuration.BaseForegroundColor = GameMenuRow.Red;
        return UIButton.GetButton(configuration, MenuActions.For(item));
    }

    private static UIButtonConfiguration Capsule(UIButtonConfiguration configuration, ShelfMenuItem item)
    {
        configuration.Title = item.Text;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        return configuration;
    }
}
